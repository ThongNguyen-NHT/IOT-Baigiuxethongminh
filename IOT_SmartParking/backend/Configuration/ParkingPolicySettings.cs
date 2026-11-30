namespace SmartParking.Api.Configuration;

public class ParkingPolicySettings
{
    public int CheckInGraceMin { get; set; } = 15;
    public int EarlyCheckInMin { get; set; } = 5;
    public int ParkingTimeoutMin { get; set; } = 10;
    public int HoldMin { get; set; } = 5;
    public int GateTransitSec { get; set; } = 60;
    public int ExtensionMin { get; set; } = 5;
    public int MaxExtensions { get; set; } = 1;
    public int MaxTotalExtensionMin { get; set; } = 15;
    public decimal PenaltyPerMinute { get; set; } = 200m;
    public decimal OverstayPenaltyPerMinute
    {
        get => PenaltyPerMinute;
        set => PenaltyPerMinute = value;
    }
    public int OverstayGraceMin { get; set; } = 30;
    public decimal OverstayFeePerBlock { get; set; } = 10000m;
    public int ScanRetryLimit { get; set; } = 3;
    public double BookableRatio { get; set; } = 0.7;
    public int MinGapBetweenBookingsMin { get; set; } = 15;
    public int MaxInLotSearching { get; set; } = 3;
    public decimal PricePerHour { get; set; } = 10000m;
    public string NoSlotPolicy { get; set; } = "FreeExit"; // "FreeExit" or "PartialRefund"
    public string MqttTopicPrefix { get; set; } = "dacn-smartparking/lot1";
    public double OccupiedMaxCm { get; set; } = 40.0;
    public double PartialMaxCm { get; set; } = 80.0;
    public string SensorMode { get; set; } = "Overhead";
    public double SensorHeightCm { get; set; } = 250.0;
    public double MinObjectHeightCm { get; set; } = 80.0;
    public double EmptyDistanceToleranceCm { get; set; } = 10.0;
    public double MinValidDistanceCm { get; set; } = 2.0;
    public double MaxValidDistanceCm { get; set; } = 400.0;
    public double MinVehicleHeightCm { get; set; } = 100.0;
    public double MaxVehicleHeightCm { get; set; } = 230.0;
    public double BaselineToleranceCm { get; set; } = 15.0;
    public int BoundaryDebounceSec { get; set; } = 8;
    public bool BoundarySensorsEnabled { get; set; } = true;
    public int OverlapWindowSec { get; set; } = 30;
    public int DeviceGraceSec { get; set; } = 30; // Thời gian chờ (giây) trước khi đánh dấu ô UNKNOWN khi nhận LWT OFFLINE lúc khởi động
    public bool DemoMode { get; set; } = false;
    public double TimeScale { get; set; } = 1.0;

    // Giờ hoạt động của bãi đỗ xe (múi giờ Việt Nam UTC+7)
    public int OpenHour { get; set; } = 6;
    public int CloseHour { get; set; } = 23;

    // Cấu hình CashCode
    public int CashCodeExpiryMin { get; set; } = 30;
    public int CashCodeMaxFailedAttempts { get; set; } = 5;

    // Khóa bí mật cho Webhook HMAC-SHA256 (mặc định cho Dev/Demo, production đặt trong user-secrets)
    public string WebhookSecret { get; set; } = "SmartParking_WebhookSecret_Key_For_Hmac_2026!";
}
