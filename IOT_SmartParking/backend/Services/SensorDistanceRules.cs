using SmartParking.Api.Configuration;

namespace SmartParking.Api.Services;

public sealed record SensorDistanceResult(bool IsValid, string Status, double? ObjectHeightCm, string? AlertType);

/// <summary>Shared distance validation and classification for physical and simulated slot sensors.</summary>
public static class SensorDistanceRules
{
    public static bool IsOverhead(ParkingPolicySettings policy) =>
        string.Equals(policy.SensorMode, "Overhead", StringComparison.OrdinalIgnoreCase);

    public static SensorDistanceResult Evaluate(ParkingPolicySettings policy, double distanceCm)
    {
        if (!double.IsFinite(distanceCm) || distanceCm < policy.MinValidDistanceCm || distanceCm > policy.MaxValidDistanceCm)
            return new(false, "", null, null);

        if (!IsOverhead(policy))
        {
            string status = distanceCm <= policy.OccupiedMaxCm ? "OCCUPIED"
                : distanceCm <= policy.PartialMaxCm ? "PARTIAL" : "FREE";
            return new(true, status, null, null);
        }

        double objectHeight = policy.SensorHeightCm - distanceCm;
        double occupiedDistance = policy.SensorHeightCm - policy.MinObjectHeightCm;
        if (distanceCm <= occupiedDistance)
        {
            if (objectHeight < policy.MinVehicleHeightCm)
                return new(true, "FREE", objectHeight, "SLOT_OBJECT_DETECTED");
            string? alert = objectHeight > policy.MaxVehicleHeightCm ? "SENSOR_HEIGHT_ANOMALY" : null;
            return new(true, "OCCUPIED", objectHeight, alert);
        }

        bool nearEmpty = Math.Abs(distanceCm - policy.SensorHeightCm) <= policy.EmptyDistanceToleranceCm;
        string? emptyAlert = nearEmpty ? null
            : distanceCm > policy.SensorHeightCm + policy.EmptyDistanceToleranceCm ? "SENSOR_DISTANCE_ANOMALY"
            : "SLOT_OBJECT_DETECTED";
        return new(true, "FREE", objectHeight > 0 ? objectHeight : null, emptyAlert);
    }
}
