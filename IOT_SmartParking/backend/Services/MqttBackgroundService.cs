
using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using MQTTnet;
using MQTTnet.Client;
using MQTTnet.Protocol;
using SmartParking.Api.Configuration;
using SmartParking.Api.Data;
using SmartParking.Api.Dtos;
using SmartParking.Api.Models;

namespace SmartParking.Api.Services;

public class MqttBackgroundService : BackgroundService, IMqttPublisher
{
    private readonly ILogger<MqttBackgroundService> _logger;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly MqttSettings _settings;
    private readonly IOptionsMonitor<ParkingPolicySettings>? _policyOptions;

    private readonly IMqttClient _client;
    
    private readonly SemaphoreSlim _messageLock = new(1, 1);
    private int _isSubscribing = 0;
    private static readonly ConcurrentDictionary<string, (double DistanceCm, DateTime Timestamp)> _recentSlotReadings = new();
    private static readonly ConcurrentDictionary<string, (string Status, DateTime Timestamp)> _recentOverheadStateChanges = new();
    private static readonly ConcurrentDictionary<string, (string Type, DateTime Timestamp)> _recentSensorAlerts = new();
    public sealed record BoundarySnapshot(string Boundary, string LeftSlot, string RightSlot, double DistanceCm, bool HasObject, DateTime UpdatedAtUtc);
    public enum BoundaryOutcome { Clear, ObjectOnLine, Overlap }
    public static BoundaryOutcome ClassifyBoundary(bool hasObject, string leftStatus, string rightStatus)
    {
        if (!hasObject) return BoundaryOutcome.Clear;
        return leftStatus is "OCCUPIED" or "OVERLAP" || rightStatus is "OCCUPIED" or "OVERLAP" ? BoundaryOutcome.Overlap : BoundaryOutcome.ObjectOnLine;
    }
    private static readonly ConcurrentDictionary<string, BoundarySnapshot> _boundaryStates = new(StringComparer.OrdinalIgnoreCase);
    public static IReadOnlyCollection<BoundarySnapshot> GetBoundaryStates() => _boundaryStates.Values.OrderBy(x => x.Boundary).ToArray();
    public static void ClearBoundaryStates() => _boundaryStates.Clear();
    public static void RestoreBoundaryStates(IEnumerable<BoundarySnapshot> snapshots)
    {
        _boundaryStates.Clear();
        foreach (var snapshot in snapshots.OrderBy(x => x.UpdatedAtUtc))
            _boundaryStates[snapshot.Boundary] = snapshot;
    }

    public async Task ProcessBoundaryForDemoAsync(string boundaryId, bool hasObject, double distanceCm)
    {
        using var scope = _scopeFactory.CreateScope();
        var policy = _policyOptions?.CurrentValue ?? new ParkingPolicySettings();
        string payload = JsonSerializer.Serialize(new { boundary = boundaryId, distanceCm, hasObject, source = "DEMO_2D", stableForMs = policy.BoundaryDebounceSec * 1000.0, eventId = $"DEMO-{boundaryId}-{DateTime.UtcNow.Ticks}" });
        await HandleBoundaryStateAsync(scope, $"boundary/{boundaryId}/state", payload);
    }
    private static readonly ConcurrentDictionary<string, DateTime> _onlineDevicesInSession = new(StringComparer.OrdinalIgnoreCase);
    private static readonly int[] ReconnectBackoffs = { 1, 2, 5, 10, 30 };

    public bool IsConnected => _client != null && _client.IsConnected;

    public static void ResetSessionDevices() => _onlineDevicesInSession.Clear();
    public static bool IsDeviceOnlineInSession(string deviceId) => _onlineDevicesInSession.ContainsKey(deviceId);
    public static void RecordDeviceOnline(string deviceId, DateTime timestamp) => _onlineDevicesInSession[deviceId] = timestamp;

    public static void RecordSlotReading(string slotId, double distanceCm, DateTime timestamp)
    {
        _recentSlotReadings[slotId] = (distanceCm, timestamp);
    }

    public static (double DistanceCm, DateTime Timestamp)? GetRecentReading(string slotId)
    {
        if (_recentSlotReadings.TryGetValue(slotId, out var reading))
            return reading;
        return null;
    }

    public static void ClearRecentReadings() => _recentSlotReadings.Clear();

    public static int GetRecentReadingsCount() => _recentSlotReadings.Count;

    public async Task PublishAsync(string topic, string payload, bool retain = false)
    {
        if (_client == null || !_client.IsConnected)
        {
            _logger.LogWarning("Không thể publish MQTT vì client chưa kết nối. Topic: {Topic}", topic);
            return;
        }

        var message = new MqttApplicationMessageBuilder()
            .WithTopic(topic)
            .WithPayload(payload)
            .WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce)
            .WithRetainFlag(retain)
            .Build();

        await _client.PublishAsync(message);
        _logger.LogDebug("MQTT Published -> {Topic}: {Payload}", topic, payload);
    }


    public MqttBackgroundService(
        ILogger<MqttBackgroundService> logger,
        IServiceScopeFactory scopeFactory,
        IOptions<MqttSettings> options,
        IOptionsMonitor<ParkingPolicySettings>? policyOptions = null)
    {
        _logger = logger;
        _scopeFactory = scopeFactory;
        _settings = options.Value;
        _policyOptions = policyOptions;

        var factory = new MqttFactory();
        _client = factory.CreateMqttClient();

        _client.ConnectedAsync += async args =>
        {
            _logger.LogInformation(
                "MQTT connected to {Host}:{Port}",
                _settings.Host,
                _settings.Port);

            await SubscribeTopicsAsync();
        };

        _client.DisconnectedAsync += args =>
        {
            _logger.LogWarning(
                "MQTT disconnected. Reason: {Reason}. Reconnecting in background loop...",
                args.Reason);

            return Task.CompletedTask;
        };

        _client.ApplicationMessageReceivedAsync +=
            HandleMessageAsync;
    }

    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        _logger.LogInformation(
            "Starting Smart Parking MQTT Subscriber");

        int reconnectAttempts = 0;

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (!_client.IsConnected)
                {
                    int targetPort = _settings.UseTls ? _settings.TlsPort : _settings.Port;
                    var optionsBuilder = new MqttClientOptionsBuilder()
                        .WithClientId(_settings.ClientId)
                        .WithTcpServer(
                            _settings.Host,
                            targetPort)
                        .WithCleanSession()
                        .WithKeepAlivePeriod(
                            TimeSpan.FromSeconds(30));

                    if (_settings.UseTls)
                    {
                        optionsBuilder.WithTlsOptions(tls => tls.UseTls());
                    }

                    if (!string.IsNullOrEmpty(_settings.Username))
                    {
                        optionsBuilder.WithCredentials(_settings.Username, _settings.Password);
                    }

                    var options = optionsBuilder.Build();

                    await _client.ConnectAsync(
                        options,
                        stoppingToken);

                    reconnectAttempts = 0;

                    // Khởi tạo/khôi phục cự ly RAM và tính toán lại OVERLAP từ DB khi vừa kết nối
                    try
                    {
                        using var initScope = _scopeFactory.CreateScope();
                        var db = initScope.ServiceProvider.GetRequiredService<SmartParkingDbContext>();
                        var notifier = initScope.ServiceProvider.GetService<IParkingNotificationService>();
                        await RestoreAndRecalculateOverlapFromDbAsync(db, this, notifier, _settings.TopicPrefix, _policyOptions?.CurrentValue.SensorMode ?? "Overhead");
                        var boundaryRows = await db.NhatKyHeThongs.AsNoTracking()
                            .Where(log => log.LoaiSuKien == "BOUNDARY_STATE" && log.NoiDung != null)
                            .OrderByDescending(log => log.ThoiGianGhiNhan)
                            .Select(log => log.NoiDung!)
                            .Take(100)
                            .ToListAsync(stoppingToken);
                        var restoredBoundaries = new List<BoundarySnapshot>();
                        var seenBoundaries = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        foreach (string content in boundaryRows)
                        {
                            try
                            {
                                var snapshot = JsonSerializer.Deserialize<BoundarySnapshot>(content);
                                if (snapshot != null && seenBoundaries.Add(snapshot.Boundary)) restoredBoundaries.Add(snapshot);
                            }
                            catch (JsonException) { }
                        }
                        RestoreBoundaryStates(restoredBoundaries);
                        bool isDemoInit = _policyOptions?.CurrentValue?.DemoMode ?? false;
                        if (isDemoInit)
                        {
                            var virtualDevs = await db.ThietBis.Where(t => t.LaThietBiAo).ToListAsync(stoppingToken);
                            foreach (var vd in virtualDevs)
                            {
                                if (vd.TrangThai == "ONLINE")
                                {
                                    _onlineDevicesInSession[vd.MaThietBi] = DateTime.UtcNow;
                                }
                            }
                        }
                        await PublishSummaryAsync(db);
                    }
                    catch (Exception initEx)
                    {
                        _logger.LogWarning(initEx, "Lỗi khôi phục RAM OVERLAP lúc khởi động MQTT.");
                    }
                }
            }
            catch (OperationCanceledException)
                when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                int delaySec = reconnectAttempts < ReconnectBackoffs.Length 
                    ? ReconnectBackoffs[reconnectAttempts] 
                    : ReconnectBackoffs[^1];
                reconnectAttempts++;

                _logger.LogWarning(
                    "Không thể kết nối MQTT Broker ({Host}:{Port}). Thử lại sau {Delay}s (Lần {Attempts}): {Message}",
                    _settings.Host,
                    _settings.Port,
                    delaySec,
                    reconnectAttempts,
                    ex.Message);

                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(delaySec), stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                continue;
            }

            try
            {
                await Task.Delay(
                    TimeSpan.FromSeconds(2),
                    stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }

        if (_client.IsConnected)
        {
            try
            {
                await _client.DisconnectAsync();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(
                    ex,
                    "Error while disconnecting MQTT");
            }
        }

        _client.Dispose();
    }

    internal async Task SubscribeTopicsAsync()
    {
        if (!_client.IsConnected)
            return;

        if (Interlocked.CompareExchange(ref _isSubscribing, 1, 0) != 0)
        {
            _logger.LogDebug("Quá trình subscribe topics đang diễn ra, bỏ qua yêu cầu trùng lặp.");
            return;
        }

        string prefix = _settings.TopicPrefix.TrimEnd('/');

        string[] topics =
        {
            $"{prefix}/gate/+/event",
            $"{prefix}/checkpoint/+/event",
            $"{prefix}/slot/+/state",
            $"{prefix}/boundary/+/state",
            $"{prefix}/device/+/status",
            $"{prefix}/resync",
            $"{prefix}/alert"
        };

        var builder = new MqttClientSubscribeOptionsBuilder();

        foreach (string topic in topics)
        {
            builder.WithTopicFilter(filter =>
            {
                filter.WithTopic(topic);
                filter.WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce);
            });
        }

        try
        {
            await _client.SubscribeAsync(builder.Build());

            _logger.LogInformation(
                "Đã subscribe thành công TẤT CẢ {Count} topic dưới prefix '{Prefix}':",
                topics.Length,
                prefix);

            foreach (string topic in topics)
            {
                _logger.LogInformation("  [SUB-OK] {Topic}", topic);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Lỗi khi subscribe topics MQTT!");
        }
        finally
        {
            Interlocked.Exchange(ref _isSubscribing, 0);
        }
    }

    private async Task HandleMessageAsync(
        MqttApplicationMessageReceivedEventArgs args)
    {
        string topic = args.ApplicationMessage.Topic ?? "";

        string payload =
            args.ApplicationMessage.ConvertPayloadToString();

        string prefix = _settings.TopicPrefix.TrimEnd('/');

        if (!topic.StartsWith(
            prefix + "/",
            StringComparison.Ordinal))
        {
            return;
        }

        string topicName = topic[(prefix.Length + 1)..];

        if (topicName == "heartbeat")
            return;

        // Giới hạn payload nhận từ public broker
        if (payload.Length > 32768)
        {
            _logger.LogWarning(
                "Oversized MQTT payload on {Topic}",
                topicName);
            return;
        }

        // Chống nghẽn: Timeout 3 giây cho lock để không chặn luồng nhận message khi broker dồn tin
        if (!await _messageLock.WaitAsync(TimeSpan.FromSeconds(3)))
        {
            _logger.LogWarning("Bỏ qua xử lý MQTT topic {Topic} do lock chờ quá 3s.", topicName);
            return;
        }

    try
    {
        using var scope = _scopeFactory.CreateScope();

        if (topicName.StartsWith("gate/") && topicName.EndsWith("/event"))
        {
            await HandleGateEventAsync(scope, topicName, payload);
            return;
        }

        if (topicName.StartsWith("checkpoint/") && topicName.EndsWith("/event"))
        {
            await HandleCheckpointEventAsync(scope, topicName, payload);
            return;
        }

        if (topicName.StartsWith("slot/") && topicName.EndsWith("/state"))
        {
            await HandleSlotStateAsync(scope, topicName, payload);
            return;
        }

        if (topicName.StartsWith("boundary/", StringComparison.OrdinalIgnoreCase) && topicName.EndsWith("/state", StringComparison.OrdinalIgnoreCase))
        {
            await HandleBoundaryStateAsync(scope, topicName, payload);
            return;
        }

        if (topicName.StartsWith("device/") && topicName.EndsWith("/status"))
        {
            await HandleDeviceStatusAsync(scope, topicName, payload);
            return;
        }

        if (topicName == "resync")
        {
            await HandleResyncAuditAsync(scope, payload);
            return;
        }

        if (topicName == "alert")
        {
            await HandleAlertMessageAsync(scope, payload);
            return;
        }

        _logger.LogDebug("MQTT unhandled topic: {Topic}", topicName);
    }
    catch (Exception ex)
    {
        _logger.LogError(ex, "MQTT processing failed: {Topic}", topicName);
    }
    finally
    {
        _messageLock.Release();
    }
}

    private async Task HandleBoundaryStateAsync(IServiceScope scope, string topicName, string payload)
    {
        try
        {
            var policy = _policyOptions?.CurrentValue ?? new ParkingPolicySettings();
            if (!policy.BoundarySensorsEnabled) return;
            var parts = topicName.Split('/');
            if (parts.Length != 3 || parts[1].Length != 3 || !parts[1].StartsWith('B') || !char.IsDigit(parts[1][1]) || !char.IsDigit(parts[1][2]))
            { _logger.LogWarning("Bỏ qua boundary topic không hợp lệ: {Topic}", topicName); return; }
            int boundaryIndex = parts[1][1] - '0';
            if (boundaryIndex is < 1 or > 7 || parts[1][2] - '0' != boundaryIndex + 1)
            { _logger.LogWarning("Bỏ qua boundary topic không hợp lệ: {Topic}", topicName); return; }

            using var doc = JsonDocument.Parse(payload);
            var root = doc.RootElement;
            if (!root.TryGetProperty("distanceCm", out var distanceProp) || !distanceProp.TryGetDouble(out double distance) || !double.IsFinite(distance) || distance < policy.MinValidDistanceCm || distance > policy.MaxValidDistanceCm ||
                !root.TryGetProperty("hasObject", out var objectProp) || objectProp.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            { _logger.LogWarning("Bỏ qua boundary payload không hợp lệ: {Topic}", topicName); return; }
            double stableForMs = root.TryGetProperty("stableForMs", out var stableProp) && stableProp.TryGetDouble(out double stable) ? stable : 0;
            if (stableForMs < policy.BoundaryDebounceSec * 1000.0) return;

            string boundary = $"B{boundaryIndex}";
            string leftId = $"E{boundaryIndex}";
            string rightId = $"E{boundaryIndex + 1}";
            var db = scope.ServiceProvider.GetRequiredService<SmartParkingDbContext>();
            var left = await db.ViTriDoXes.FindAsync(leftId);
            var right = await db.ViTriDoXes.FindAsync(rightId);
            if (left == null || right == null) { _logger.LogWarning("Boundary {Boundary} tham chiếu ô không tồn tại", boundary); return; }

            var snapshot = new BoundarySnapshot(boundary, leftId, rightId, distance, objectProp.GetBoolean(), DateTime.UtcNow);
            bool hadObject = _boundaryStates.TryGetValue(boundary, out var prior) && prior.HasObject;
            bool boundaryStateChanged = prior == null || prior.HasObject != snapshot.HasObject;
            _boundaryStates[boundary] = snapshot;
            var notifier = scope.ServiceProvider.GetService<IParkingNotificationService>();
            if (notifier != null) await notifier.NotifyBoundaryUpdatedAsync(snapshot);
            bool isDemoBoundary = root.TryGetProperty("source", out var sourceProp) && sourceProp.ValueKind == JsonValueKind.String && sourceProp.GetString() == "DEMO_2D";
            if (boundaryStateChanged || isDemoBoundary)
            {
                db.NhatKyHeThongs.Add(new NhatKyHeThong
                {
                    LoaiSuKien = "BOUNDARY_STATE",
                    NguonSuKien = isDemoBoundary ? "DEMO_2D" : "ESP32",
                    MucDo = snapshot.HasObject ? "WARNING" : "INFO",
                    NoiDung = JsonSerializer.Serialize(snapshot),
                    ThoiGianGhiNhan = snapshot.UpdatedAtUtc
                });
                await db.SaveChangesAsync();
            }
            if (!boundaryStateChanged) return;

            string prefix = _settings.TopicPrefix.TrimEnd('/');
            if (snapshot.HasObject)
            {
                bool leftOccupied = left.TrangThai == "OCCUPIED";
                bool rightOccupied = right.TrangThai == "OCCUPIED";
                var outcome = ClassifyBoundary(true, left.TrangThai, right.TrangThai);
                if (outcome == BoundaryOutcome.Overlap)
                {
                    foreach (var slot in new[] { left, right })
                    {
                        if (!ViTriDoXe.IsValidStatus("OVERLAP")) { _logger.LogWarning("Bỏ qua trạng thái không hợp lệ OVERLAP tại {Slot}", slot.MaViTri); continue; }
                        if (slot.TrangThai != "OVERLAP")
                        {
                            string old = slot.TrangThai;
                            slot.TrangThai = "OVERLAP";
                            slot.LanCapNhat = snapshot.UpdatedAtUtc;
                            db.LichSuCamBiens.Add(new LichSuCamBien { MaViTri = slot.MaViTri, KhoangCachCm = slot.KhoangCachCm ?? (decimal)distance, TrangThaiCu = old, TrangThaiMoi = "OVERLAP", ThoiGianGhiNhan = snapshot.UpdatedAtUtc });
                        }
                        if (notifier != null) await notifier.NotifySlotChangedAsync(slot.MaViTri, "OVERLAP", slot.KhoangCachCm);
                        await PublishAsync($"{prefix}/slot/{slot.MaViTri}/cmd", "YELLOW", retain: false);
                    }
                    string message = $"Cảm biến ranh giới {boundary} thấy vật ổn định; ô {leftId} {(leftOccupied ? "có xe" : "trống")}, ô {rightId} {(rightOccupied ? "có xe" : "trống")}. Ghi nhận OVERLAP cho hai ô kề.";
                    db.NhatKyHeThongs.Add(new NhatKyHeThong { LoaiSuKien = "BOUNDARY_OVERLAP", NguonSuKien = "ESP32", MucDo = "WARNING", NoiDung = message });
                    await PublishAsync($"{prefix}/alert", JsonSerializer.Serialize(new { source = "BACKEND", @event = "BOUNDARY_OVERLAP", boundary, between = new[] { leftId, rightId }, message }), retain: false);
                    if (notifier != null) await notifier.NotifyAlertAsync("BOUNDARY_OVERLAP", message);
                    await db.SaveChangesAsync();
                    if (notifier != null) await notifier.NotifySlotsReloadAsync();
                }
                else if (outcome == BoundaryOutcome.ObjectOnLine && !hadObject)
                {
                    string message = $"Có vật trên vạch {boundary} giữa hai ô đang trống ({leftId}, {rightId}); chưa kết luận xe lấn ô.";
                    db.NhatKyHeThongs.Add(new NhatKyHeThong { LoaiSuKien = "OBJECT_ON_LINE", NguonSuKien = "ESP32", MucDo = "WARNING", NoiDung = message });
                    await db.SaveChangesAsync();
                    await PublishAsync($"{prefix}/alert", JsonSerializer.Serialize(new { source = "BACKEND", @event = "OBJECT_ON_LINE", boundary, between = new[] { leftId, rightId }, message }), retain: false);
                    if (notifier != null) await notifier.NotifyAlertAsync("OBJECT_ON_LINE", message);
                }
                return;
            }

            if (hadObject)
            {
                foreach (var slot in new[] { left, right })
                {
                    if (slot.TrangThai != "OVERLAP") continue;
                    bool stillCoveredByNeighbor = _boundaryStates.Values.Any(other => other.HasObject && other.Boundary != boundary && (other.LeftSlot == slot.MaViTri || other.RightSlot == slot.MaViTri));
                    if (stillCoveredByNeighbor) continue;
                    var reading = SensorDistanceRules.Evaluate(policy, (double)(slot.KhoangCachCm ?? (decimal)policy.SensorHeightCm), slot.BaselineCm.HasValue ? (double)slot.BaselineCm.Value : null);
                    string resolved = reading.IsValid ? reading.Status : "UNKNOWN";
                    if (slot.TrangThai is "GUIDING" or "BOOKED" or "BOOKED_FUTURE" or "HELD") resolved = slot.TrangThai;
                    if (!ViTriDoXe.IsValidStatus(resolved)) { _logger.LogWarning("Bỏ qua trạng thái không hợp lệ '{Status}' khi gỡ boundary {Boundary}", resolved, boundary); continue; }
                    string old = slot.TrangThai;
                    slot.TrangThai = resolved;
                    slot.LanCapNhat = snapshot.UpdatedAtUtc;
                    db.LichSuCamBiens.Add(new LichSuCamBien { MaViTri = slot.MaViTri, KhoangCachCm = slot.KhoangCachCm ?? (decimal)distance, TrangThaiCu = old, TrangThaiMoi = resolved, ThoiGianGhiNhan = snapshot.UpdatedAtUtc });
                    if (notifier != null) await notifier.NotifySlotChangedAsync(slot.MaViTri, resolved, slot.KhoangCachCm);
                    await PublishAsync($"{prefix}/slot/{slot.MaViTri}/cmd", resolved == "OCCUPIED" ? "RED" : "GREEN", retain: false);
                }
                db.NhatKyHeThongs.Add(new NhatKyHeThong { LoaiSuKien = "BOUNDARY_RESOLVED", NguonSuKien = "ESP32", MucDo = "INFO", NoiDung = $"Vật đã rời vạch {boundary}; hai ô được đối soát theo cảm biến giữa ô." });
                await db.SaveChangesAsync();
                if (notifier != null) { await notifier.NotifySlotsReloadAsync(); await notifier.NotifyAlertAsync("BOUNDARY_RESOLVED", $"Vật đã rời vạch {boundary}."); }
                await PublishAsync($"{prefix}/alert", JsonSerializer.Serialize(new { source = "BACKEND", @event = "BOUNDARY_RESOLVED", boundary, resolved = true }), retain: false);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning("Bỏ qua lỗi boundary {Topic}: {Message}", topicName, ex.Message);
        }
    }
    private async Task HandleGateEventAsync(IServiceScope scope, string topicName, string payload)
    {
        var parts = topicName.Split('/');
        if (parts.Length < 3) return;
        string gateId = parts[1].ToLowerInvariant();

        var gateService = scope.ServiceProvider.GetRequiredService<GateService>();
        long? orderId = null;
        string? eventId = null;

        try
        {
            if (payload.TrimStart().StartsWith("{"))
            {
                using var doc = JsonDocument.Parse(payload);
                if (doc.RootElement.TryGetProperty("eventId", out var eProp))
                    eventId = eProp.GetString();
                if (doc.RootElement.TryGetProperty("orderId", out var prop))
                    orderId = prop.GetInt64();
            }
            else if (payload.Contains("|"))
            {
                var p = payload.Split('|');
                if (p.Length > 1 && long.TryParse(p[1], out long id))
                    orderId = id;
            }
            else if (long.TryParse(payload, out long directId))
            {
                orderId = directId;
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Không thể parse payload gate event: {Payload}", payload);
        }

        if (gateId == "in")
        {
            await gateService.ProcessGateInPassAsync(orderId);
            _logger.LogInformation("Gate IN pass thành công (OrderId: {OrderId}, EventId: {EventId}).", orderId?.ToString() ?? "Auto-matched", eventId ?? "N/A");
        }
        else if (gateId == "out")
        {
            await gateService.ScanGateOutAsync(new GateOutScanRequest { OrderId = orderId });
            _logger.LogInformation("Gate OUT pass thành công (OrderId: {OrderId}, EventId: {EventId}).", orderId?.ToString() ?? "Auto-matched", eventId ?? "N/A");
        }

        if (!string.IsNullOrEmpty(eventId))
        {
            await PublishEventAckAsync(eventId);
        }
    }

    private async Task HandleCheckpointEventAsync(IServiceScope scope, string topicName, string payload)
    {
        var parts = topicName.Split('/');
        if (parts.Length < 3) return;
        string checkpointId = parts[1];

        var gateService = scope.ServiceProvider.GetRequiredService<GateService>();
        long? orderId = null;
        string? eventId = null;

        try
        {
            if (payload.TrimStart().StartsWith("{"))
            {
                using var doc = JsonDocument.Parse(payload);
                if (doc.RootElement.TryGetProperty("eventId", out var eProp))
                    eventId = eProp.GetString();
                if (doc.RootElement.TryGetProperty("orderId", out var prop))
                    orderId = prop.GetInt64();
            }
            else if (long.TryParse(payload, out long id))
            {
                orderId = id;
            }
        }
        catch { }

        await gateService.PassCheckpointAsync(checkpointId, orderId);

        if (!string.IsNullOrEmpty(eventId))
        {
            await PublishEventAckAsync(eventId);
        }
    }

    public async Task PublishEventAckAsync(string eventId)
    {
        if (_client == null || !_client.IsConnected) return;

        try
        {
            string topic = _settings.TopicPrefix.TrimEnd('/') + "/ack";
            string json = JsonSerializer.Serialize(new { eventId });

            var message = new MqttApplicationMessageBuilder()
                .WithTopic(topic)
                .WithPayload(json)
                .WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce)
                .WithRetainFlag(false)
                .Build();

            await _client.PublishAsync(message);
            _logger.LogInformation("Sent ACK for eventId: {EventId}", eventId);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to publish event ACK for {EventId}", eventId);
        }
    }

    private async Task HandleSlotStateAsync(IServiceScope scope, string topicName, string payload)
    {
        try
        {
            var parts = topicName.Split('/');
            if (parts.Length < 3) return;
            string slotId = parts[1].ToUpperInvariant();

            double distanceCm = -1;
            try
            {
                if (payload.TrimStart().StartsWith("{"))
                {
                    using var doc = JsonDocument.Parse(payload);
                    if (doc.RootElement.TryGetProperty("distanceCm", out var dProp))
                    {
                        if (dProp.ValueKind == JsonValueKind.Number && dProp.TryGetDouble(out double val))
                            distanceCm = val;
                    }
                    else if (doc.RootElement.TryGetProperty("distance", out var distProp))
                    {
                        if (distProp.ValueKind == JsonValueKind.Number && distProp.TryGetDouble(out double val))
                            distanceCm = val;
                    }
                }
                else if (double.TryParse(payload, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out double parsedVal))
                {
                    distanceCm = parsedVal;
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning("Bỏ qua tin nhắn slot state không đúng định dạng JSON: {Topic} - {Payload} ({Error})", topicName, payload, ex.Message);
                return;
            }

            var policy = _policyOptions?.CurrentValue ?? new ParkingPolicySettings { SensorMode = "Horizontal" };
            var reading = SensorDistanceRules.Evaluate(policy, distanceCm);
            if (!reading.IsValid)
            {
                _logger.LogWarning("Bỏ qua giá trị khoảng cách ngoài phạm vi cấu hình: {DistanceCm} trên {Topic} (Payload: {Payload})", distanceCm, topicName, payload);
                return;
            }

            var db = scope.ServiceProvider.GetRequiredService<SmartParkingDbContext>();
            var slot = await db.ViTriDoXes.FindAsync(slotId);
            if (slot == null)
            {
                _logger.LogWarning("Không tìm thấy ô đỗ {SlotId} trong cơ sở dữ liệu.", slotId);
                return;
            }

            reading = SensorDistanceRules.Evaluate(policy, distanceCm, slot.BaselineCm.HasValue ? (double)slot.BaselineCm.Value : null);

            DateTime now = DateTime.UtcNow;
            _recentSlotReadings[slotId] = (distanceCm, now);

            string oldStatus = slot.TrangThai;
            string newStatus;

            if (SensorDistanceRules.IsOverhead(policy))
            {
                newStatus = reading.Status == "FREE" && oldStatus is "GUIDING" or "BOOKED" or "BOOKED_FUTURE" or "HELD"
                    ? oldStatus
                    : reading.Status;
                if (reading.AlertType != null &&
                    (!_recentSensorAlerts.TryGetValue(slotId, out var priorAlert) || priorAlert.Type != reading.AlertType || (now - priorAlert.Timestamp).TotalSeconds >= 30))
                {
                    _recentSensorAlerts[slotId] = (reading.AlertType, now);
                    string detail = reading.ObjectHeightCm.HasValue
                        ? $"distance={distanceCm:F1}cm, estimatedHeight={reading.ObjectHeightCm.Value:F1}cm"
                        : $"distance={distanceCm:F1}cm";
                    _logger.LogWarning("{AlertType} at {SlotId}: {Detail}", reading.AlertType, slotId, detail);
                    db.NhatKyHeThongs.Add(new NhatKyHeThong
                    {
                        LoaiSuKien = reading.AlertType,
                        NguonSuKien = "ESP32",
                        MucDo = "WARNING",
                        NoiDung = $"{reading.AlertType}: ô {slotId}, {detail}. Chiều cao vật = SensorHeightCm - distanceCm."
                    });
                    await PublishAsync($"{_settings.TopicPrefix.TrimEnd('/')}/alert",
                        JsonSerializer.Serialize(new { source = "BACKEND", @event = reading.AlertType, slot = slotId, distanceCm, objectHeightCm = reading.ObjectHeightCm }));
                    var objectNotifier = scope.ServiceProvider.GetService<IParkingNotificationService>();
                    if (objectNotifier != null)
                        await objectNotifier.NotifyAlertAsync(reading.AlertType, $"{reading.AlertType} tại ô {slotId} ({detail})");
                }

                if (oldStatus != newStatus && newStatus == "OCCUPIED")
                {
                    _recentOverheadStateChanges[slotId] = (newStatus, now);
                    string? suspect = await FindSuspectedOverheadOverlapAsync(db, slotId, now, policy.OverlapWindowSec);
                    if (suspect != null)
                    {
                        const string eventType = "SUSPECTED_OVERLAP";
                        string message = $"Nghi ngờ đỗ lấn giữa {slotId} và {suspect}: hai ô kề nhau cùng chuyển OCCUPIED trong {policy.OverlapWindowSec}s, không có đơn khớp. Cần kiểm tra thực địa; cảm biến trên cao không xác nhận OVERLAP.";
                        db.NhatKyHeThongs.Add(new NhatKyHeThong
                        {
                            LoaiSuKien = eventType,
                            NguonSuKien = "BACKEND",
                            MucDo = "WARNING",
                            NoiDung = message
                        });
                        await PublishAsync($"{_settings.TopicPrefix.TrimEnd('/')}/alert",
                            JsonSerializer.Serialize(new { source = "BACKEND", @event = eventType, slot = slotId, adjacent = suspect, suspected = true, message }));
                        var suspectNotifier = scope.ServiceProvider.GetService<IParkingNotificationService>();
                        if (suspectNotifier != null)
                            await suspectNotifier.NotifyAlertAsync(eventType, message);
                    }
                }
            }
            // Horizontal mode preserves the former 40/80 cm behavior.
            else if (distanceCm <= 40.0)
            {
                newStatus = "OCCUPIED";
            }
            else if (distanceCm <= 80.0)
            {
                string? adjacentSlotId = FindAdjacentSlotWithPartial(slotId, now, 30);
                if (adjacentSlotId != null)
                {
                    newStatus = "OVERLAP";

                    // Đồng thời cập nhật ô liền kề trong DB sang OVERLAP nếu chưa là OVERLAP
                    var adjSlot = await db.ViTriDoXes.FindAsync(adjacentSlotId);
                    if (adjSlot != null && adjSlot.TrangThai != "OVERLAP")
                    {
                        adjSlot.TrangThai = "OVERLAP";
                        adjSlot.LanCapNhat = now;
                    }

                    string prefix = _settings.TopicPrefix.TrimEnd('/');
                    await PublishAsync($"{prefix}/alert", $"{{\"source\":\"BACKEND\",\"event\":\"OVERLAP\",\"slot\":\"{slotId}\",\"adjacent\":\"{adjacentSlotId}\",\"distanceCm\":{distanceCm}}}");
                    await PublishAsync($"{prefix}/slot/{slotId}/cmd", "YELLOW");
                    await PublishAsync($"{prefix}/slot/{adjacentSlotId}/cmd", "YELLOW");

                    var alertNotifier = scope.ServiceProvider.GetService<IParkingNotificationService>();
                    if (alertNotifier != null)
                    {
                        await alertNotifier.NotifyAlertAsync("OVERLAP", $"Phát hiện xe đỗ lấn vạch giữa ô {slotId} và {adjacentSlotId} (cự ly: {distanceCm:F1} cm)");
                    }

                    db.NhatKyHeThongs.Add(new NhatKyHeThong
                    {
                        LoaiSuKien = "OVERLAP_WARNING",
                        NguonSuKien = "ESP32",
                        MucDo = "WARNING",
                        NoiDung = $"Phát hiện đỗ lấn vạch (OVERLAP) tại ô {slotId} (cự ly {distanceCm:F1}cm) liên đới ô liền kề {adjacentSlotId}."
                    });
                }
                else
                {
                    // PARTIAL chỉ tồn tại trong bộ đệm RAM để phát hiện OVERLAP, KHÔNG BAO GIỜ ghi vào cột TrangThai
                    if (slot.TrangThai == "GUIDING" || slot.TrangThai == "BOOKED" || slot.TrangThai == "HELD")
                    {
                        newStatus = slot.TrangThai;
                    }
                    else
                    {
                        newStatus = "FREE";
                    }
                }
            }
            else
            {
                if (slot.TrangThai == "GUIDING" || slot.TrangThai == "BOOKED" || slot.TrangThai == "HELD")
                {
                    newStatus = slot.TrangThai;
                }
                else
                {
                    newStatus = "FREE";
                }
            }

            // Boundary and bay sensors publish independently. Re-check an active
            // line when its adjacent bay later reports a vehicle, regardless of
            // which MQTT message arrived first.
            if (newStatus == "OCCUPIED" && await ApplyBoundaryOverlapForOccupiedSlotAsync(scope, db, slot, distanceCm, now))
                newStatus = "OVERLAP";

            bool hasParkedBooking = await db.DonDatChoViTris
                .AnyAsync(v => v.MaViTri == slotId && v.DonDatCho.TrangThai == "PARKED");
            if (hasParkedBooking && newStatus == "FREE" && (slot.TrangThai is "OCCUPIED" or "OVERLAP"))
            {
                newStatus = slot.TrangThai;
            }

            // Kiểm tra tập hợp trạng thái hợp lệ trước khi ghi vào DB (9 giá trị hợp lệ của CK_ViTriDoXe_TrangThai)
            if (!ViTriDoXe.IsValidStatus(newStatus))
            {
                _logger.LogWarning("Bỏ qua trạng thái không hợp lệ '{NewStatus}' cho ô {SlotId} (Payload: {Payload}). Chỉ chấp nhận 9 trạng thái hợp lệ.",
                    newStatus, slotId, payload);
                return;
            }

            decimal previousDistance = slot.KhoangCachCm ?? -1m;
            slot.KhoangCachCm = (decimal)distanceCm;
            slot.TrangThai = newStatus;
            slot.LanCapNhat = now;

            if (oldStatus != newStatus)
            {
                db.LichSuCamBiens.Add(new LichSuCamBien
                {
                    MaViTri = slot.MaViTri,
                    KhoangCachCm = slot.KhoangCachCm,
                    TrangThaiCu = oldStatus,
                    TrangThaiMoi = newStatus,
                    ThoiGianGhiNhan = now
                });
            }

            if (newStatus is "OCCUPIED" or "OVERLAP")
            {
                var activeOrder = await db.DonDatChos
                    .Include(d => d.DonDatChoViTris)
                    .Where(d => (d.TrangThai == "ENTERED" || d.TrangThai == "PAID") && d.DonDatChoViTris.Any(v => v.MaViTri == slotId))
                    .FirstOrDefaultAsync();

                if (activeOrder != null)
                {
                    activeOrder.TrangThai = "PARKED";
                    foreach (var detail in activeOrder.DonDatChoViTris.Where(v => v.MaViTri == slotId))
                    {
                        detail.TrangThai = "OCCUPIED";
                        detail.ThoiGianVaoO = now;
                    }

                    db.NhatKyHeThongs.Add(new NhatKyHeThong
                    {
                        MaDon = activeOrder.MaDon,
                        LoaiSuKien = "VEHICLE_PARKED",
                        NguonSuKien = "ESP32",
                        MucDo = "INFO",
                        NoiDung = $"Xe đã đỗ an toàn vào ô {slotId}. Đơn chuyển sang PARKED."
                    });

                    string prefix = _settings.TopicPrefix.TrimEnd('/');
                    await PublishAsync($"{prefix}/slot/{slotId}/cmd", "RED");

                    // Khi xe đỗ thành công -> Số xe tìm chỗ giảm -> Tự động mở lại cổng vào nếu đang HOLD
                    int searchingCount = await db.DonDatChos.CountAsync(d => d.TrangThai == "ENTERED" && d.MaDon != activeOrder.MaDon);
                    if (searchingCount < 3)
                    {
                        await PublishAsync($"{prefix}/gate/in/cmd", "{\"cmd\":\"OPEN\",\"reason\":\"UNHOLD\",\"message\":\"Bãi xe đã thông thoáng\"}");
                    }
                }
            }

            await db.SaveChangesAsync();

            var notifier = scope.ServiceProvider.GetService<IParkingNotificationService>();
            bool statusChanged = oldStatus != newStatus;
            bool distanceChanged = previousDistance < 0m || Math.Abs(previousDistance - (decimal)distanceCm) >= 1m;
            if (notifier != null && (statusChanged || distanceChanged))
            {
                await notifier.NotifySlotChangedAsync(slot.MaViTri, newStatus, (decimal)distanceCm);
                if (statusChanged)
                    await notifier.NotifySlotsReloadAsync();
            }

            if (statusChanged)
                await PublishSummaryAsync(db);
        }
        catch (DbUpdateException dbEx)
        {
            _logger.LogWarning("Lỗi cập nhật CSDL khi xử lý {Topic}: {Message} (Payload: {Payload})",
                topicName, dbEx.InnerException?.Message ?? dbEx.Message, payload);
        }
        catch (Exception ex)
        {
            _logger.LogWarning("Lỗi xử lý {Topic}: {Message} (Payload: {Payload})",
                topicName, ex.Message, payload);
        }
    }

    private async Task<bool> ApplyBoundaryOverlapForOccupiedSlotAsync(
        IServiceScope scope,
        SmartParkingDbContext db,
        ViTriDoXe occupiedSlot,
        double distanceCm,
        DateTime now)
    {
        var activeBoundaries = _boundaryStates.Values
            .Where(boundary => boundary.HasObject &&
                (boundary.LeftSlot == occupiedSlot.MaViTri || boundary.RightSlot == occupiedSlot.MaViTri))
            .ToList();

        foreach (var boundary in activeBoundaries)
        {
            var left = await db.ViTriDoXes.FindAsync(boundary.LeftSlot);
            var right = await db.ViTriDoXes.FindAsync(boundary.RightSlot);
            if (left == null || right == null) continue;

            string leftStatus = left.MaViTri == occupiedSlot.MaViTri ? "OCCUPIED" : left.TrangThai;
            string rightStatus = right.MaViTri == occupiedSlot.MaViTri ? "OCCUPIED" : right.TrangThai;
            if (ClassifyBoundary(true, leftStatus, rightStatus) != BoundaryOutcome.Overlap) continue;

            bool newlyClassified = left.TrangThai != "OVERLAP" || right.TrangThai != "OVERLAP";
            foreach (var relatedSlot in new[] { left, right })
            {
                if (relatedSlot.TrangThai == "OVERLAP") continue;
                string oldStatus = relatedSlot.TrangThai;
                relatedSlot.TrangThai = "OVERLAP";
                relatedSlot.LanCapNhat = now;
                if (relatedSlot.MaViTri != occupiedSlot.MaViTri)
                {
                    db.LichSuCamBiens.Add(new LichSuCamBien
                    {
                        MaViTri = relatedSlot.MaViTri,
                        KhoangCachCm = relatedSlot.KhoangCachCm ?? (decimal)boundary.DistanceCm,
                        TrangThaiCu = oldStatus,
                        TrangThaiMoi = "OVERLAP",
                        ThoiGianGhiNhan = now
                    });
                }
                var notifier = scope.ServiceProvider.GetService<IParkingNotificationService>();
                if (notifier != null)
                    await notifier.NotifySlotChangedAsync(relatedSlot.MaViTri, "OVERLAP", relatedSlot.KhoangCachCm);
                await PublishAsync($"{_settings.TopicPrefix.TrimEnd('/')}/slot/{relatedSlot.MaViTri}/cmd", "YELLOW", retain: false);
            }

            if (newlyClassified)
            {
                string message = $"Cảm biến ranh giới {boundary.Boundary} và cảm biến ô xác nhận xe lấn vạch giữa {boundary.LeftSlot} và {boundary.RightSlot}.";
                db.NhatKyHeThongs.Add(new NhatKyHeThong
                {
                    LoaiSuKien = "BOUNDARY_OVERLAP",
                    NguonSuKien = "ESP32",
                    MucDo = "WARNING",
                    NoiDung = message
                });
                await PublishAsync($"{_settings.TopicPrefix.TrimEnd('/')}/alert",
                    JsonSerializer.Serialize(new { source = "BACKEND", @event = "BOUNDARY_OVERLAP", boundary = boundary.Boundary, between = new[] { boundary.LeftSlot, boundary.RightSlot }, message }),
                    retain: false);
                var notifier = scope.ServiceProvider.GetService<IParkingNotificationService>();
                if (notifier != null)
                    await notifier.NotifyAlertAsync("BOUNDARY_OVERLAP", message);
            }

            return true;
        }

        return false;
    }

    public static async Task<int> RestoreAndRecalculateOverlapFromDbAsync(
        SmartParkingDbContext db,
        IMqttPublisher? mqtt = null,
        IParkingNotificationService? notifier = null,
        string prefix = "dacn-smartparking/lot1",
        string sensorMode = "Horizontal")
    {
        if (string.Equals(sensorMode, "Overhead", StringComparison.OrdinalIgnoreCase))
            return 0;
        DateTime now = DateTime.UtcNow;
        var slots = await db.ViTriDoXes
            .Where(s => s.KhoangCachCm != null)
            .ToListAsync();

        int overlapCount = 0;
        foreach (var slot in slots)
        {
            double dist = (double)slot.KhoangCachCm!.Value;
            _recentSlotReadings[slot.MaViTri] = (dist, now);
        }

        var partialSlots = slots.Where(s => (double)s.KhoangCachCm!.Value > 40.0 && (double)s.KhoangCachCm!.Value <= 80.0).ToList();

        foreach (var slot in partialSlots)
        {
            string? adjId = FindAdjacentSlotWithPartial(slot.MaViTri, now, 30);
            if (adjId != null)
            {
                var adjSlot = slots.FirstOrDefault(s => s.MaViTri == adjId);
                if (adjSlot != null && slot.TrangThai != "OVERLAP")
                {
                    slot.TrangThai = "OVERLAP";
                    adjSlot.TrangThai = "OVERLAP";
                    slot.LanCapNhat = now;
                    adjSlot.LanCapNhat = now;
                    overlapCount++;

                    if (mqtt != null)
                    {
                        string p = prefix.TrimEnd('/');
                        await mqtt.PublishAsync($"{p}/alert", $"{{\"source\":\"BACKEND\",\"event\":\"OVERLAP\",\"slot\":\"{slot.MaViTri}\",\"adjacent\":\"{adjId}\",\"distanceCm\":{slot.KhoangCachCm}}}", retain: false);
                        await mqtt.PublishAsync($"{p}/slot/{slot.MaViTri}/cmd", "YELLOW", retain: false);
                        await mqtt.PublishAsync($"{p}/slot/{adjId}/cmd", "YELLOW", retain: false);
                    }

                    if (notifier != null)
                    {
                        await notifier.NotifyAlertAsync("OVERLAP", $"Phục hồi: Phát hiện đỗ lấn vạch giữa ô {slot.MaViTri} và {adjId}");
                    }
                }
            }
        }

        if (overlapCount > 0)
        {
            await db.SaveChangesAsync();
            if (notifier != null)
            {
                await notifier.NotifySlotsReloadAsync();
            }
        }

        return overlapCount;
    }

    public async Task PublishSummaryAsync(SmartParkingDbContext db)
    {
        try
        {
            var counts = await db.ViTriDoXes
                .GroupBy(s => s.TrangThai)
                .Select(g => new { Status = g.Key, Count = g.Count() })
                .ToListAsync();

            int total = counts.Sum(c => c.Count);
            int free = counts.FirstOrDefault(c => c.Status == "FREE")?.Count ?? 0;
            int occupied = counts.FirstOrDefault(c => c.Status == "OCCUPIED")?.Count ?? 0;
            int overlap = counts.FirstOrDefault(c => c.Status == "OVERLAP")?.Count ?? 0;

            string prefix = _settings.TopicPrefix.TrimEnd('/');
            string summaryJson = System.Text.Json.JsonSerializer.Serialize(new
            {
                total,
                free,
                occupied,
                overlap
            });

            await PublishAsync($"{prefix}/summary", summaryJson, retain: true);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Lỗi publish MQTT summary");
        }
    }

    private static string? FindAdjacentSlotWithPartial(string slotId, DateTime now, int windowSec)
    {
        if (slotId.Length < 2) return null;
        char row = slotId[0];
        if (!int.TryParse(slotId[1..], out int col)) return null;

        int[] adjacentCols = { col - 1, col + 1 };
        foreach (int adjCol in adjacentCols)
        {
            if (adjCol < 1 || adjCol > 8) continue;
            string adjId = $"{row}{adjCol}";
            if (_recentSlotReadings.TryGetValue(adjId, out var reading))
            {
                if (reading.DistanceCm > 40.0 && reading.DistanceCm <= 80.0 && (now - reading.Timestamp).TotalSeconds <= windowSec)
                {
                    return adjId;
                }
            }
        }
        return null;
    }

    private static async Task<string?> FindSuspectedOverheadOverlapAsync(
        SmartParkingDbContext db, string slotId, DateTime now, int windowSec)
    {
        if (slotId.Length < 2 || !int.TryParse(slotId[1..], out int col)) return null;
        foreach (int adjacentCol in new[] { col - 1, col + 1 })
        {
            if (adjacentCol is < 1 or > 8) continue;
            string adjacentId = $"{slotId[0]}{adjacentCol}";
            if (!_recentOverheadStateChanges.TryGetValue(adjacentId, out var changed) ||
                changed.Status != "OCCUPIED" || (now - changed.Timestamp).TotalSeconds > windowSec) continue;

            bool hasMatchingOrder = await db.DonDatChoViTris.AnyAsync(v =>
                (v.MaViTri == slotId || v.MaViTri == adjacentId) &&
                (v.DonDatCho.TrangThai == "ENTERED" || v.DonDatCho.TrangThai == "PARKED" || v.DonDatCho.TrangThai == "GUIDING"));
            if (!hasMatchingOrder) return adjacentId;
        }
        return null;
    }

    private async Task HandleDeviceStatusAsync(IServiceScope scope, string topicName, string payload)
    {
        var parts = topicName.Split('/');
        if (parts.Length < 3) return;
        string deviceId = parts[1];
        string status = payload.Trim().ToUpperInvariant();

        var db = scope.ServiceProvider.GetRequiredService<SmartParkingDbContext>();
        DateTime now = DateTime.UtcNow;

        // 1. Chỉ xử lý status/LWT của thiết bị có trong bảng ThietBi; thiết bị lạ thì log một dòng cảnh báo và bỏ qua
        var dev = await db.ThietBis.FindAsync(deviceId);
        if (dev == null)
        {
            _logger.LogWarning("thiết bị không đăng ký: {DeviceId}", deviceId);
            return;
        }

        bool isDemoMode = _policyOptions?.CurrentValue?.DemoMode ??
            (scope.ServiceProvider.GetService<IOptions<ParkingPolicySettings>>()?.Value?.DemoMode ?? false);
        if (isDemoMode && dev.LaThietBiAo && status == "OFFLINE")
        {
            _logger.LogInformation("DemoMode=true: Thiết bị ảo {DeviceId} được coi là ONLINE mặc định. Bỏ qua tín hiệu OFFLINE tự động từ MQTT broker (chỉ UNKNOWN khi người dùng chủ động ngắt điện trong Demo/Hardware).", deviceId);
            return;
        }

        // Cập nhật trạng thái thiết bị trong bảng ThietBi
        dev.TrangThai = status;
        dev.LanCapNhat = now;

        var notifier = scope.ServiceProvider.GetService<IParkingNotificationService>();
        if (notifier != null)
        {
            await notifier.NotifyDeviceChangedAsync(deviceId, status, now);
        }

        // 2. Bỏ hardcode hàng E, lấy HangO trực tiếp từ cấu hình ThietBi
        string? targetRow = dev.HangO?.ToUpperInvariant();

        if (status == "OFFLINE")
        {
            // 3. Chỉ coi là mất điện thật khi thiết bị đã từng ONLINE trong phiên chạy hiện tại
            bool wasOnlineInSession = _onlineDevicesInSession.ContainsKey(deviceId);

            if (wasOnlineInSession)
            {
                // Mất điện thật trong phiên chạy
                await ApplyDeviceOfflineAsync(scope, db, dev, targetRow, now);
            }
            else
            {
                // Tin retained OFFLINE cũ lúc khởi động: chỉ ghi trạng thái thiết bị = OFFLINE trong DB
                await db.SaveChangesAsync();

                int graceSec = 30;
                var policyOpts = scope.ServiceProvider.GetService<IOptions<ParkingPolicySettings>>();
                if (policyOpts?.Value?.DeviceGraceSec > 0)
                {
                    graceSec = policyOpts.Value.DeviceGraceSec;
                }

                _logger.LogInformation(
                    "Nhận trạng thái OFFLINE lúc khởi động cho thiết bị {DeviceId}. Chờ {GraceSec}s trước khi kiểm tra đánh dấu ô.",
                    deviceId,
                    graceSec);

                if (!string.IsNullOrEmpty(targetRow))
                {
                    _ = Task.Run(async () =>
                    {
                        try
                        {
                            await Task.Delay(TimeSpan.FromSeconds(graceSec));
                            if (!_onlineDevicesInSession.ContainsKey(deviceId))
                            {
                                using var graceScope = _scopeFactory.CreateScope();
                                var graceDb = graceScope.ServiceProvider.GetRequiredService<SmartParkingDbContext>();
                                var graceDev = await graceDb.ThietBis.FindAsync(deviceId);
                                if (graceDev != null && graceDev.TrangThai == "OFFLINE" && !_onlineDevicesInSession.ContainsKey(deviceId))
                                {
                                    _logger.LogWarning(
                                        "Hết {GraceSec}s grace period, thiết bị {DeviceId} vẫn chưa online. Đánh dấu hàng {Row} là UNKNOWN.",
                                        graceSec,
                                        deviceId,
                                        targetRow);

                                    await ApplyDeviceOfflineAsync(graceScope, graceDb, graceDev, targetRow, DateTime.UtcNow);
                                }
                            }
                        }
                        catch (Exception ex)
                        {
                            _logger.LogWarning("Lỗi xử lý grace period cho thiết bị {DeviceId}: {Msg}", deviceId, ex.Message);
                        }
                    });
                }
            }
        }
        else if (status == "ONLINE")
        {
            _onlineDevicesInSession[deviceId] = now;

            db.NhatKyHeThongs.Add(new NhatKyHeThong
            {
                LoaiSuKien = "DEVICE_ONLINE",
                NguonSuKien = "ESP32",
                MucDo = "INFO",
                NoiDung = $"Thiết bị {deviceId} đã kết nối lại (ONLINE)."
            });
            await db.SaveChangesAsync();
            _logger.LogInformation("Device {DeviceId} is ONLINE.", deviceId);

            if (!string.IsNullOrEmpty(targetRow))
            {
                await HandleResyncAuditAsync(scope, targetRow);
            }
        }
    }

    private async Task ApplyDeviceOfflineAsync(IServiceScope scope, SmartParkingDbContext db, ThietBi dev, string? targetRow, DateTime now)
    {
        if (!string.IsNullOrEmpty(targetRow))
        {
            var affectedSlots = await db.ViTriDoXes.Where(s => s.Hang == targetRow).ToListAsync();
            foreach (var slot in affectedSlots)
            {
                slot.TrangThai = "UNKNOWN";
                slot.LanCapNhat = now;
            }
            _logger.LogWarning("Device {DeviceId} OFFLINE LWT trigger. Marked row {Row} slots as UNKNOWN.", dev.MaThietBi, targetRow);
        }

        db.NhatKyHeThongs.Add(new NhatKyHeThong
        {
            LoaiSuKien = "DEVICE_OFFLINE_LWT",
            NguonSuKien = "ESP32",
            MucDo = "ERROR",
            NoiDung = $"Mất kết nối thiết bị {dev.MaThietBi} (LWT OFFLINE). {(targetRow != null ? $"Các ô đỗ hàng {targetRow} đã chuyển sang UNKNOWN." : "Thiết bị cổng đã ngắt kết nối.")}"
        });

        await db.SaveChangesAsync();

        string prefix = _settings.TopicPrefix.TrimEnd('/');
        await PublishAsync($"{prefix}/alert", $"{{\"source\":\"BACKEND\",\"event\":\"DEVICE_OFFLINE\",\"deviceId\":\"{dev.MaThietBi}\",\"message\":\"LWT trigger: Device {dev.MaThietBi} disconnected\"}}");

        var notifier = scope.ServiceProvider.GetService<IParkingNotificationService>();
        if (notifier != null)
        {
            await notifier.NotifyAlertAsync("DEVICE_OFFLINE", $"Thiết bị {dev.MaThietBi} mất kết nối (LWT)");
            await notifier.NotifyDeviceChangedAsync(dev.MaThietBi, "OFFLINE", now);
            await notifier.NotifySlotsReloadAsync();
        }
    }

    private async Task HandleResyncAuditAsync(IServiceScope scope, string targetRowOrPayload)
    {
        var db = scope.ServiceProvider.GetRequiredService<SmartParkingDbContext>();
        DateTime now = DateTime.UtcNow;

        string? filterRow = null;
        if (!string.IsNullOrEmpty(targetRowOrPayload) && targetRowOrPayload.Length <= 2)
        {
            filterRow = targetRowOrPayload.ToUpperInvariant();
        }
        else if (!string.IsNullOrEmpty(targetRowOrPayload) && targetRowOrPayload.StartsWith("esp32_row_"))
        {
            filterRow = targetRowOrPayload["esp32_row_".Length..].ToUpperInvariant();
        }

        var slotsQuery = db.ViTriDoXes.AsQueryable();
        if (!string.IsNullOrEmpty(filterRow))
        {
            slotsQuery = slotsQuery.Where(s => s.Hang == filterRow);
        }
        var targetSlots = await slotsQuery.ToListAsync();

        foreach (var slot in targetSlots)
        {
            bool hasValidBookingOrSession = await db.DonDatChoViTris
                .AnyAsync(v => v.MaViTri == slot.MaViTri &&
                               (v.DonDatCho.TrangThai == "ENTERED" ||
                                v.DonDatCho.TrangThai == "PARKED" ||
                                v.DonDatCho.TrangThai == "GUIDING"));

            if ((slot.KhoangCachCm <= 40m || slot.TrangThai == "OCCUPIED") && !hasValidBookingOrSession)
            {
                db.NhatKyHeThongs.Add(new NhatKyHeThong
                {
                    LoaiSuKien = "UNAUTHORIZED_PARKING",
                    NguonSuKien = "BACKEND_AUDIT",
                    MucDo = "WARNING",
                    NoiDung = $"Cảnh báo: Phát hiện xe đỗ chui / trái phép tại ô {slot.MaViTri} (Cảm biến báo có xe nhưng không có đơn đặt chỗ hợp lệ)."
                });

                string prefix = _settings.TopicPrefix.TrimEnd('/');
                await PublishAsync($"{prefix}/alert", $"{{\"source\":\"BACKEND\",\"event\":\"UNAUTHORIZED_PARKING\",\"slot\":\"{slot.MaViTri}\",\"message\":\"Xe đỗ chui tại ô {slot.MaViTri}\"}}");
                _logger.LogWarning("Phát hiện xe đỗ chui tại ô {SlotId} qua Resync Audit.", slot.MaViTri);

                var notifier = scope.ServiceProvider.GetService<IParkingNotificationService>();
                if (notifier != null)
                {
                    await notifier.NotifyAlertAsync("UNAUTHORIZED_PARKING", $"Phát hiện xe đỗ chui tại ô {slot.MaViTri}");
                }
            }
            else if (slot.TrangThai == "UNKNOWN")
            {
                slot.TrangThai = hasValidBookingOrSession ? "OCCUPIED" : "FREE";
                slot.LanCapNhat = now;
            }

            // Gửi lại màu đèn LED hiện tại cho thiết bị (không dùng retain)
            string ledCmd = slot.TrangThai switch
            {
                "OCCUPIED" => "RED",
                "OVERLAP" => "YELLOW",
                "GUIDING" => "BLUE",
                _ => "GREEN"
            };
            string pfx = _settings.TopicPrefix.TrimEnd('/');
            await PublishAsync($"{pfx}/slot/{slot.MaViTri}/cmd", ledCmd, retain: false);
        }

        await db.SaveChangesAsync();

        var finalNotifier = scope.ServiceProvider.GetService<IParkingNotificationService>();
        if (finalNotifier != null)
        {
            await finalNotifier.NotifySlotsReloadAsync();
        }

        // Khôi phục RAM readings và tính toán lại OVERLAP, sau đó đẩy summary
        await RestoreAndRecalculateOverlapFromDbAsync(db, this, finalNotifier, _settings.TopicPrefix, _policyOptions?.CurrentValue.SensorMode ?? "Overhead");
        await PublishSummaryAsync(db);
    }

    private async Task HandleAlertMessageAsync(IServiceScope scope, string payload)
    {
        try
        {
            using var doc = JsonDocument.Parse(payload);
            var root = doc.RootElement;

            // Nếu cảnh báo do chính Backend phát đi (mang cờ "source": "BACKEND"), bỏ qua để tránh ghi đè / trùng lặp
            if (root.TryGetProperty("source", out var srcElem) &&
                string.Equals(srcElem.GetString(), "BACKEND", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            // Đọc loại sự kiện (type hoặc event)
            string alertType = "ALERT";
            if (root.TryGetProperty("type", out var typeElem))
            {
                alertType = typeElem.GetString() ?? "ALERT";
            }
            else if (root.TryGetProperty("event", out var eventElem))
            {
                alertType = eventElem.GetString() ?? "ALERT";
            }

            // Đọc nội dung thông điệp
            string message = "Cảnh báo từ thiết bị";
            if (root.TryGetProperty("message", out var msgElem))
            {
                message = msgElem.GetString() ?? message;
            }
            else if (alertType == "UNAUTHORIZED_ENTRY")
            {
                message = "Phát hiện xe tiếp cận barie khi cổng vào đang đóng!";
            }
            else if (root.TryGetProperty("slot", out var slotElem))
            {
                message = $"Cảnh báo {alertType} tại vị trí {slotElem.GetString()}";
            }

            // 1. Ghi nhận vào bảng NhatKyHeThong trên SQL Server
            var db = scope.ServiceProvider.GetRequiredService<SmartParkingDbContext>();
            var log = new NhatKyHeThong
            {
                LoaiSuKien = alertType,
                NguonSuKien = "ESP32",
                MucDo = "WARNING",
                NoiDung = message,
                Mqtttopic = $"{_settings.TopicPrefix.TrimEnd('/')}/alert",
                ThoiGianGhiNhan = DateTime.UtcNow
            };
            db.NhatKyHeThongs.Add(log);
            await db.SaveChangesAsync();

            _logger.LogWarning("Đã lưu NhatKyHeThong cảnh báo từ ESP32: {Type} - {Message}", alertType, message);

            // 2. Đẩy thông báo thời gian thực lên SignalR cho admin.html và staff.html
            var notifier = scope.ServiceProvider.GetService<IParkingNotificationService>();
            if (notifier != null)
            {
                await notifier.NotifyAlertAsync(alertType, message, new { source = "ESP32", payload });
                await notifier.NotifySystemLogAsync(alertType, "WARNING", message, "ESP32");
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Lỗi xử lý alert từ MQTT payload: {Payload}", payload);
        }
    }
}
