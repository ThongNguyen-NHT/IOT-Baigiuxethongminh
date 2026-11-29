using System;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using MQTTnet;
using MQTTnet.Client;

namespace SmartParking.Simulator;

public class Program
{
    private static bool SensorModeOverhead => !string.Equals(
        Environment.GetEnvironmentVariable("SMARTPARKING_SENSOR_MODE"),
        "Horizontal",
        StringComparison.OrdinalIgnoreCase);
    private const double SensorHeightCm = 250.0;
    private const double EmptyDistanceCm = SensorHeightCm;
    private const double ParkedDistanceCm = SensorHeightCm - 150.0;
    private static IMqttClient? _mqttClient;
    private static string _brokerHost = "broker.hivemq.com";
    private static int _brokerPort = 1883;
    private static string _prefix = "dacn-smartparking/lot1";
    private static string _clientId = "sim-" + Guid.NewGuid().ToString("N");
    private static volatile bool _isClearingRetained = false;

    public static async Task Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        Console.WriteLine("==================================================================");
        Console.WriteLine("    SMART PARKING - THIẾT BỊ GIẢ LẬP IOT (MQTT SIMULATOR)       ");
        Console.WriteLine("==================================================================");

        var factory = new MqttFactory();
        _mqttClient = factory.CreateMqttClient();

        var options = new MqttClientOptionsBuilder()
            .WithTcpServer(_brokerHost, _brokerPort)
            .WithClientId(_clientId)
            .WithCleanSession(true)
            .WithKeepAlivePeriod(TimeSpan.FromSeconds(30))
            .Build();

        Console.Write($"[SIM] Đang kết nối tới MQTT Broker {_brokerHost}:{_brokerPort}... ");
        try
        {
            await _mqttClient.ConnectAsync(options);
            Console.WriteLine("THÀNH CÔNG!");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"THẤT BẠI ({ex.Message}).");
            Console.WriteLine("[SIM] Tiếp tục với chế độ giả lập offline/retry...");
        }

        // Đăng ký nhận tin nhắn phản hồi từ backend để hiển thị kết quả kiểm thử
        _mqttClient.ApplicationMessageReceivedAsync += e =>
        {
            if (e.ApplicationMessage.Retain)
            {
                _retainedTopicsDiscovered.Add(e.ApplicationMessage.Topic);
            }
            if (_isClearingRetained) return Task.CompletedTask;
            string topic = e.ApplicationMessage.Topic;
            string payload = Encoding.UTF8.GetString(e.ApplicationMessage.PayloadSegment);
            Console.ForegroundColor = ConsoleColor.Cyan;
            Console.WriteLine($"\n[MQTT <- BACKEND] Topic: {topic}\nPayload: {payload}");
            Console.ResetColor();
            Console.Write("\nSim> ");
            return Task.CompletedTask;
        };

        try
        {
            await _mqttClient.SubscribeAsync($"{_prefix}/#");
            Console.WriteLine($"[SIM] Đã subscribe topic '{_prefix}/#' để lắng nghe phản hồi.");
        }
        catch
        {
            // Ignore subscribe failure in offline demo
        }

        if (args.Length > 0)
        {
            await ExecuteCommandAsync(string.Join(" ", args));
            if (_mqttClient != null && _mqttClient.IsConnected)
            {
                await _mqttClient.DisconnectAsync();
            }
            Console.WriteLine("[SIM] Đã hoàn thành lệnh và thoát.");
            return;
        }

        PrintHelp();

        while (true)
        {
            Console.Write("\nSim> ");
            string? input = Console.ReadLine();
            if (input == null) break;
            if (string.IsNullOrWhiteSpace(input)) continue;

            string cmd = input.Trim();
            if (cmd.Equals("exit", StringComparison.OrdinalIgnoreCase) || cmd.Equals("quit", StringComparison.OrdinalIgnoreCase))
            {
                break;
            }

            await ExecuteCommandAsync(cmd);
        }

        if (_mqttClient != null && _mqttClient.IsConnected)
        {
            await _mqttClient.DisconnectAsync();
        }
        Console.WriteLine("[SIM] Đã tắt công cụ giả lập.");
    }

    private static void PrintHelp()
    {
        Console.WriteLine("\nDANH SÁCH LỆNH CÓ THỂ THỰC HIỆN:");
        Console.WriteLine($"  1. state <slotId> <distanceCm>        : Gửi khoảng cách {(SensorModeOverhead ? "từ cảm biến trên cao xuống" : "tới vật theo phương ngang")} (ví dụ: state E1 {(SensorModeOverhead ? ParkedDistanceCm : 30.5)})");
        Console.WriteLine("  2. boundary <B12..B78> <distanceCm>  : Gửi cảm biến ranh giới (ví dụ: boundary B34 120)");
        Console.WriteLine("  2. pass <orderId>                     : Xe qua cổng vào barie (PASS|orderId)");
        Console.WriteLine("  3. leave <orderId>                    : Xe qua cổng ra barie (LEAVE|orderId)");
        Console.WriteLine("  4. checkpoint <cpId> [orderId]        : Xe qua checkpoint nội bộ (ví dụ: checkpoint CP1 101)");
        Console.WriteLine("  5. status <deviceId> <ONLINE|OFFLINE> : Gửi trạng thái LWT (ví dụ: status esp32_row_e OFFLINE)");
        Console.WriteLine("  6. resync                             : Gửi yêu cầu resync đồng bộ dữ liệu");
        Console.WriteLine("  7. snapshot                           : Gửi snapshot cảm biến toàn bộ các ô hàng E");
        Console.WriteLine("  8. scenario <1|2|3|4|5|6>             : Chạy kịch bản tự động:");
        Console.WriteLine("       - scenario 1: Xe vào bình thường (Pass cổng -> Checkpoint -> Vào ô)");
        Console.WriteLine(SensorModeOverhead
            ? "       - scenario 2: Hai ô kề cùng OCCUPIED (cảnh báo nghi ngờ đỗ lấn; không ghi OVERLAP)"
            : "       - scenario 2: Xe đỗ lấn vạch (OVERLAP giữa E1 và E2)");
        Console.WriteLine("       - scenario 3: Mất điện (LWT OFFLINE) rồi online lại (ONLINE + Resync)");
        Console.WriteLine("       - scenario 4: Bãi đông xe (Gate HOLD) và tự mở lại khi xe vào ô");
        Console.WriteLine("       - scenario 5: Ma trận cự ly E1 (30, 60, 75, 150, 200, -1, NaN)");
        Console.WriteLine("       - scenario 6: Xe E3, vật trên vạch B34 rồi xóa vạch");
        Console.WriteLine("  9. clear-retained                     : Xóa sạch toàn bộ tin nhắn retained dưới prefix");
        Console.WriteLine("  Chế độ mặc định: Overhead (250cm); đặt SMARTPARKING_SENSOR_MODE=Horizontal để kiểm thử ngưỡng cũ.");
        Console.WriteLine("  help                                  : Xem lại trợ giúp");
        Console.WriteLine("  exit                                  : Thoát chương trình");
    }

    public static async Task ExecuteCommandAsync(string commandLine)
    {
        string[] parts = commandLine.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return;

        string verb = parts[0].ToLowerInvariant();

        try
        {
            switch (verb)
            {
                case "help":
                    PrintHelp();
                    break;

                case "state":
                    if (parts.Length < 3)
                    {
                        Console.WriteLine("Cú pháp: state <slotId> <distanceCm> (ví dụ: state E1 35.0)");
                        return;
                    }
                    string slotId = parts[1].ToUpperInvariant();
                    if (!double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double dist))
                    {
                        Console.WriteLine("Cự ly phải là số (ví dụ 100, -1 hoặc NaN); không gửi dữ liệu thay thế.");
                        return;
                    }
                    await PublishStateAsync(slotId, dist);
                    break;

                case "boundary":
                    if (parts.Length < 3 || !double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double boundaryDistance))
                    {
                        Console.WriteLine("Cú pháp: boundary <B12..B78> <distanceCm> (ví dụ: boundary B34 120)");
                        return;
                    }
                    await PublishBoundaryStateAsync(parts[1].ToUpperInvariant(), boundaryDistance);
                    break;

                case "pass":
                    await PublishGateInPassAsync();
                    break;

                case "leave":
                    await PublishGateOutLeaveAsync();
                    break;

                case "checkpoint":
                    string cpId = parts.Length > 1 ? parts[1].ToUpperInvariant() : "CP1";
                    await PublishCheckpointAsync(cpId);
                    break;

                case "status":
                    string devId = parts.Length > 1 ? parts[1] : "esp32_row_e";
                    string devState = parts.Length > 2 ? parts[2].ToUpperInvariant() : "ONLINE";
                    await PublishDeviceStatusAsync(devId, devState);
                    break;

                case "resync":
                    await PublishResyncAsync();
                    break;

                case "snapshot":
                    string row = parts.Length > 1 ? parts[1].ToUpperInvariant() : "E";
                    await PublishSnapshotAsync(row);
                    break;

                case "scenario":
                    string sc = parts.Length > 1 ? parts[1].ToLowerInvariant() : "1";
                    await RunScenarioAsync(sc);
                    break;

                case "clear-retained":
                case "clear_retained":
                    await ClearRetainedAsync();
                    break;

                default:
                    Console.WriteLine($"Lệnh không hợp lệ: '{verb}'. Gõ 'help' để xem danh sách.");
                    break;
            }
        }
        catch (Exception ex)
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"[LỖI]: {ex.Message}");
            Console.ResetColor();
        }
    }

    public static async Task PublishStateAsync(string slotId, double distanceCm)
    {
        string topic = $"{_prefix}/slot/{slotId}/state";
        string payload = double.IsFinite(distanceCm)
            ? JsonSerializer.Serialize(new
            {
                spot = slotId,
                distanceCm = Math.Round(distanceCm, 1)
            })
            : JsonSerializer.Serialize(new
            {
                spot = slotId,
                distanceCm = double.IsNaN(distanceCm) ? "NaN" : distanceCm > 0 ? "Infinity" : "-Infinity"
            });
        await PublishAsync(topic, payload, retain: true);
        Console.WriteLine($"[SIM -> MQTT] Gửi trạng thái ô: {topic} => {payload}");
    }

    public static async Task PublishBoundaryStateAsync(string boundaryId, double distanceCm)
    {
        string boundary = boundaryId.Trim().ToUpperInvariant();
        if (boundary.Length != 3 || boundary[0] != 'B' || boundary[1] is < '1' or > '7' || boundary[2] - '0' != boundary[1] - '0' + 1)
            throw new ArgumentException("Boundary phải là một trong B12, B23, B34, B45, B56, B67, B78.");
        int firstSlot = boundary[1] - '0';
        string left = $"E{firstSlot}";
        string right = $"E{firstSlot + 1}";
        string topic = $"{_prefix}/boundary/{boundary}/state";
        string payload = JsonSerializer.Serialize(new
        {
            boundary,
            between = new[] { left, right },
            distanceCm = double.IsFinite(distanceCm) ? Math.Round(distanceCm, 1) : 0,
            hasObject = double.IsFinite(distanceCm) && distanceCm < SensorHeightCm - 80.0,
            stableForMs = 8000,
            eventId = $"SIM-{boundary}-{Guid.NewGuid():N}"
        });
        await PublishAsync(topic, payload, retain: true);
        Console.WriteLine($"[SIM -> MQTT] Boundary {boundary}: {topic} => {payload}");
    }

    public static async Task PublishGateInPassAsync()
    {
        string topic = $"{_prefix}/gate/in/event";
        string eventId = "in_evt_" + Guid.NewGuid().ToString("N")[..8];
        string payload = JsonSerializer.Serialize(new { type = "pass", eventId });
        await PublishAsync(topic, payload, retain: false);
        Console.WriteLine($"[SIM -> MQTT] Gửi sự kiện qua cổng vào: {topic} => {payload}");
    }

    public static async Task PublishGateOutLeaveAsync()
    {
        string topic = $"{_prefix}/gate/out/event";
        string eventId = "out_evt_" + Guid.NewGuid().ToString("N")[..8];
        string payload = JsonSerializer.Serialize(new { type = "leave", eventId });
        await PublishAsync(topic, payload, retain: false);
        Console.WriteLine($"[SIM -> MQTT] Gửi sự kiện qua cổng ra: {topic} => {payload}");
    }

    public static async Task PublishCheckpointAsync(string cpId)
    {
        string topic = $"{_prefix}/checkpoint/{cpId}/event";
        string eventId = "cp_evt_" + Guid.NewGuid().ToString("N")[..8];
        string payload = JsonSerializer.Serialize(new { type = "pass", eventId });
        await PublishAsync(topic, payload, retain: false);
        Console.WriteLine($"[SIM -> MQTT] Gửi sự kiện checkpoint {cpId}: {topic} => {payload}");
    }

    public static async Task PublishDeviceStatusAsync(string deviceId, string status)
    {
        string topic = $"{_prefix}/device/{deviceId}/status";
        await PublishAsync(topic, status, retain: true);
        Console.WriteLine($"[SIM -> MQTT] Gửi trạng thái thiết bị LWT: {topic} => {status}");
    }

    public static async Task PublishResyncAsync()
    {
        string topic = $"{_prefix}/resync";
        string payload = JsonSerializer.Serialize(new { action = "REQUEST_RESYNC" });
        await PublishAsync(topic, payload, retain: false);
        Console.WriteLine($"[SIM -> MQTT] Gửi yêu cầu Resync: {topic} => {payload}");
    }

    public static async Task PublishSnapshotAsync(string row = "E")
    {
        string r = string.IsNullOrWhiteSpace(row) ? "E" : row.Trim().ToUpperInvariant();
        Console.WriteLine($"[SIM -> MQTT] Gửi Snapshot cảm biến cho hàng {r} (8 ô {r}1..{r}8)...");
        for (int i = 1; i <= 8; i++)
        {
            string slotId = $"{r}{i}";
            double dist = (i == 3) ? (SensorModeOverhead ? ParkedDistanceCm : 30.0) : (SensorModeOverhead ? EmptyDistanceCm : 200.0);
            await PublishStateAsync(slotId, dist);
            await Task.Delay(15);
        }
    }

    private static async Task RunScenarioAsync(string scenario)
    {
        switch (scenario)
        {
            case "1":
            case "normal":
                Console.WriteLine("\n--- [KỊCH BẢN 1]: XE VÀO BÌNH THƯỜNG ---");
                Console.WriteLine("Bước 1: Xe qua cổng vào barie (PASS)...");
                await PublishGateInPassAsync();
                await Task.Delay(1500);

                Console.WriteLine("Bước 2: Xe đi qua trạm kiểm soát CP1 (Gia hạn thời gian tìm ô)...");
                await PublishCheckpointAsync("CP1");
                await Task.Delay(1500);

                double parkedDistance = SensorModeOverhead ? ParkedDistanceCm : 28.5;
                Console.WriteLine($"Bước 3: Xe lùi an toàn vào ô E1 (Cảm biến báo {parkedDistance:F1} cm)...");
                await PublishStateAsync("E1", parkedDistance);
                Console.WriteLine("[KỊCH BẢN 1 HOÀN TẤT]: Backend ghi nhận xe PARKED, đèn LED chuyển ĐỎ.");
                break;

            case "2":
            case "overlap":
                Console.WriteLine(SensorModeOverhead
                    ? "\n--- [KỊCH BẢN 2]: NGHI NGỜ ĐỖ LẤN (OVERHEAD) ---"
                    : "\n--- [KỊCH BẢN 2]: XE ĐỖ LẤN VẠCH (OVERLAP) ---");
                double firstDistance = SensorModeOverhead ? ParkedDistanceCm : 65.0;
                double secondDistance = SensorModeOverhead ? ParkedDistanceCm : 70.0;
                Console.WriteLine($"Bước 1: Cảm biến ô E1 báo {firstDistance:F1} cm...");
                await PublishStateAsync("E1", firstDistance);
                await Task.Delay(1000);

                Console.WriteLine($"Bước 2: Cảm biến ô liền kề E2 báo {secondDistance:F1} cm...");
                await PublishStateAsync("E2", secondDistance);
                Console.WriteLine(SensorModeOverhead
                    ? "[HOÀN TẤT]: Backend chỉ phát cảnh báo nghi ngờ; trạng thái ô không đổi thành OVERLAP."
                    : "[HOÀN TẤT]: Backend phát hiện OVERLAP, bật đèn VÀNG và phát cảnh báo!");
                break;

            case "3":
            case "outage":
                Console.WriteLine("\n--- [KỊCH BẢN 3]: MẤT ĐIỆN VÀ ONLINE LẠI (LWT & RESYNC) ---");
                Console.WriteLine("Bước 1: Thiết bị ESP32 mất điện/đứt mạng đột ngột (LWT báo OFFLINE)...");
                await PublishDeviceStatusAsync("esp32_row_e", "OFFLINE");
                Console.WriteLine(">> Backend nhận LWT, đánh dấu toàn bộ ô hàng E sang UNKNOWN.");
                await Task.Delay(2000);

                Console.WriteLine("Bước 2: Thiết bị có điện trở lại, kết nối MQTT broker và báo ONLINE...");
                await PublishDeviceStatusAsync("esp32_row_e", "ONLINE");
                await Task.Delay(1000);

                Console.WriteLine("Bước 3: Thiết bị gửi tin nhắn Resync yêu cầu Backend kiểm toán trạng thái...");
                await PublishResyncAsync();
                await Task.Delay(1000);

                Console.WriteLine("Bước 4: Thiết bị gửi Snapshot cảm biến thực tế để khôi phục trạng thái...");
                await PublishSnapshotAsync();
                Console.WriteLine("[KỊCH BẢN 3 HOÀN TẤT]: Backend hoàn tất Audit và khôi phục ô đỗ.");
                break;

            case "4":
            case "congestion":
                Console.WriteLine("\n--- [KỊCH BẢN 4]: BÃI ĐÔNG (HOLD) VÀ TỰ MỞ LẠI KHI XE VÀO Ô ---");
                Console.WriteLine("Bước 1: Bãi đang có nhiều xe tìm chỗ (MaxInLotSearching = 3)...");
                Console.WriteLine("Bước 2: Một xe tìm thấy ô và đỗ an toàn vào ô E1 (cự ly 30cm)...");
                await PublishStateAsync("E1", 30.0);
                Console.WriteLine("[KỊCH BẢN 4 HOÀN TẤT]: Backend phát hiện số xe tìm chỗ giảm, tự động phát lệnh UNHOLD/OPEN cho cổng vào!");
                break;

            case "5":
            case "sensor-matrix":
                Console.WriteLine("\n--- [KỊCH BẢN 5]: MA TRẬN CỰ LY CẢM BIẾN E1 ---");
                double[] distances = { 30, 60, 75, 150, 200, -1, double.NaN };
                foreach (double distance in distances)
                {
                    string label = double.IsNaN(distance) ? "NaN" : distance.ToString("F1", CultureInfo.InvariantCulture);
                    Console.WriteLine($"Gửi E1 distanceCm={label}...");
                    await PublishStateAsync("E1", distance);
                    await Task.Delay(300);
                }
                Console.WriteLine("[KỊCH BẢN 5 HOÀN TẤT]: kiểm tra API/DB và cảnh báo cho từng mẫu.");
                break;

            case "6":
            case "boundary":
                Console.WriteLine("\n--- [KỊCH BẢN 6]: CẢM BIẾN RANH GIỚI B34 ---");
                await PublishStateAsync("E3", ParkedDistanceCm);
                await Task.Delay(500);
                await PublishBoundaryStateAsync("B34", 120);
                await Task.Delay(500);
                await PublishBoundaryStateAsync("B34", EmptyDistanceCm);
                Console.WriteLine("[KỊCH BẢN 6 HOÀN TẤT]: kiểm tra trạng thái E3/E4, Alert và GET /api/boundaries.");
                break;

            default:
                Console.WriteLine($"Kịch bản '{scenario}' không tồn tại. Chọn 1, 2, 3, 4, 5 hoặc 6.");
                break;
        }
    }

    private static async Task PublishAsync(string topic, string payload, bool retain)
    {
        if (_mqttClient == null || !_mqttClient.IsConnected)
        {
            Console.WriteLine($"[OFFLINE MODE] Msg to {topic}: {payload}");
            return;
        }

        var message = new MqttApplicationMessageBuilder()
            .WithTopic(topic)
            .WithPayload(payload)
            .WithQualityOfServiceLevel(MQTTnet.Protocol.MqttQualityOfServiceLevel.AtLeastOnce)
            .WithRetainFlag(retain)
            .Build();

        await _mqttClient.PublishAsync(message);
    }

    private static readonly HashSet<string> _retainedTopicsDiscovered = new(StringComparer.OrdinalIgnoreCase);

    public static async Task ClearRetainedAsync()
    {
        if (_mqttClient == null || !_mqttClient.IsConnected)
        {
            Console.WriteLine("[SIM] LỖI: Không thể kết nối broker để xóa retained.");
            return;
        }

        _isClearingRetained = true;
        try
        {
            Console.WriteLine($"[SIM] Đang quét và xóa toàn bộ tin nhắn retained dưới prefix '{_prefix}'...");

            // Đợi 1.5 giây để nhận toàn bộ tin retained từ broker
            Console.WriteLine("[SIM] Đang lắng nghe tin retained từ broker (1.5 giây)...");
            await Task.Delay(1500);

            // Danh sách các topic đã biết trong hệ thống để chủ động clear (phòng trường hợp broker không kịp push)
            var targetTopics = new HashSet<string>(_retainedTopicsDiscovered, StringComparer.OrdinalIgnoreCase);
            var knownTopics = new List<string>
            {
                $"{_prefix}/gate/in/cmd",
                $"{_prefix}/gate/out/cmd",
                $"{_prefix}/gate/in/event",
                $"{_prefix}/gate/out/event",
                $"{_prefix}/guide/cmd",
                $"{_prefix}/display/cmd",
                $"{_prefix}/summary",
                $"{_prefix}/alert",
                $"{_prefix}/ack",
                $"{_prefix}/resync",
                $"{_prefix}/checkpoint/CP1/event",
                $"{_prefix}/checkpoint/CP2/event",
                $"{_prefix}/device/esp32_lot1/status",
                $"{_prefix}/device/esp32_lot1/power",
                $"{_prefix}/device/esp32_gate/status",
                $"{_prefix}/device/esp32_gate/power",
            };

            string[] rows = { "A", "B", "C", "D", "E" };
            foreach (var r in rows)
            {
                knownTopics.Add($"{_prefix}/device/esp32_row_{r.ToLowerInvariant()}/status");
                knownTopics.Add($"{_prefix}/device/esp32_row_{r.ToLowerInvariant()}/power");
                for (int col = 1; col <= 8; col++)
                {
                    string slotId = $"{r}{col}";
                    knownTopics.Add($"{_prefix}/slot/{slotId}/state");
                    knownTopics.Add($"{_prefix}/slot/{slotId}/cmd");
                }
            }

            foreach (var t in knownTopics)
            {
                targetTopics.Add(t);
            }

            Console.WriteLine($"[SIM] Tổng số topic cần dọn dẹp: {targetTopics.Count}. Đang gửi bản tin xóa...");

            int clearedCount = 0;
            foreach (string topic in targetTopics)
            {
                try
                {
                    // Xóa retained bằng cách publish payload rỗng (0 bytes) kèm retain: true với QoS 0
                    var emptyMsg = new MqttApplicationMessageBuilder()
                        .WithTopic(topic)
                        .WithPayload(Array.Empty<byte>())
                        .WithQualityOfServiceLevel(MQTTnet.Protocol.MqttQualityOfServiceLevel.AtMostOnce)
                        .WithRetainFlag(true)
                        .Build();

                    await _mqttClient.PublishAsync(emptyMsg);
                    clearedCount++;
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[SIM] Lỗi xóa topic {topic}: {ex.Message}");
                }
            }

            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine($"[SIM] THÀNH CÔNG: Đã xóa retained cho {clearedCount} topic dưới prefix '{_prefix}'!");
            Console.ResetColor();
        }
        finally
        {
            _isClearingRetained = false;
        }
    }
}
