using System.Text.Json;
using CFS.YardOps.Application.Equipment.DTOs;
using CFS.YardOps.Application.Tasks.DTOs;
using CFS.YardOps.Domain.Entities;

namespace CFS.YardOps.Application.Equipment;

internal static class EquipmentHealthHelper
{
    internal const int DefaultHeartbeatTimeoutSeconds = 120;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    internal static string NormalizeSensorStatus(string? rawStatus, bool enabled)
    {
        if (!enabled)
        {
            return "DISABLED";
        }

        var normalized = (rawStatus ?? string.Empty).Trim().ToUpperInvariant();
        return normalized switch
        {
            "ONLINE" or "ON" or "UP" or "CONNECTED" or "OK" or "ACTIVE" or "HEALTHY" => "ONLINE",
            "OFFLINE" or "OFF" or "DOWN" or "DISCONNECTED" or "INACTIVE" or "TIMEOUT" => "OFFLINE",
            "FAULT" or "ERROR" or "WARNING" or "DEGRADED" => "FAULT",
            "DISABLED" => "DISABLED",
            _ => "UNKNOWN"
        };
    }

    internal static (string EffectiveStatus, string? Reason) ResolveEffectiveSensorStatus(
        YardEquipmentSensor sensor,
        int heartbeatTimeoutSeconds,
        DateTimeOffset now)
    {
        if (!sensor.Enabled)
        {
            return ("DISABLED", sensor.StatusReason);
        }

        var timeout = Math.Max(15, heartbeatTimeoutSeconds);
        if (sensor.LastHeartbeatAt.HasValue && (now - sensor.LastHeartbeatAt.Value).TotalSeconds > timeout)
        {
            return ("OFFLINE", "Heartbeat timeout");
        }

        return (NormalizeSensorStatus(sensor.Status, true), sensor.StatusReason);
    }

    internal static (string ConnectivityStatus, int TotalSensors, int SensorsOnline, int SensorsOffline) ComputeEquipmentConnectivity(
        YardEquipmentDevice? device,
        IReadOnlyList<YardEquipmentSensor> sensors,
        DateTimeOffset now)
    {
        var timeout = Math.Max(15, device?.HeartbeatTimeoutSeconds ?? DefaultHeartbeatTimeoutSeconds);
        var lastHb = device?.LastHeartbeatAt;
        var equipmentTimedOut = lastHb.HasValue && (now - lastHb.Value).TotalSeconds > timeout;

        if (sensors.Count == 0)
        {
            if (equipmentTimedOut)
            {
                return ("OFFLINE", 0, 0, 0);
            }

            var existing = (device?.ConnectivityStatus ?? "UNKNOWN").Trim().ToUpperInvariant();
            return (string.IsNullOrWhiteSpace(existing) ? "UNKNOWN" : existing, 0, 0, 0);
        }

        var enabledCount = 0;
        var onlineCount = 0;
        var offlineCount = 0;

        foreach (var sensor in sensors)
        {
            var (effStatus, _) = ResolveEffectiveSensorStatus(sensor, timeout, now);
            if (!sensor.Enabled)
            {
                continue;
            }

            enabledCount++;
            if (effStatus == "ONLINE")
            {
                onlineCount++;
            }
            else if (effStatus is "OFFLINE" or "FAULT")
            {
                offlineCount++;
            }
        }

        if (enabledCount == 0)
        {
            return ("UNKNOWN", sensors.Count, 0, 0);
        }

        if (equipmentTimedOut || (onlineCount == 0 && offlineCount > 0))
        {
            return ("OFFLINE", sensors.Count, equipmentTimedOut ? 0 : onlineCount, equipmentTimedOut ? enabledCount : offlineCount);
        }

        if (onlineCount == enabledCount)
        {
            return ("ONLINE", sensors.Count, onlineCount, 0);
        }

        if (offlineCount > 0 || onlineCount > 0)
        {
            return ("DEGRADED", sensors.Count, onlineCount, offlineCount);
        }

        return ("UNKNOWN", sensors.Count, onlineCount, offlineCount);
    }

    internal static EquipmentDto MapEquipmentDto(
        YardEquipment eq,
        YardEquipmentDevice? device,
        IReadOnlyList<YardEquipmentSensor> sensors,
        DateTimeOffset now)
    {
        var (connectivity, totalSensors, onlineCount, offlineCount) = ComputeEquipmentConnectivity(device, sensors, now);
        return new EquipmentDto(
            eq.EquipmentId,
            eq.Type,
            eq.MakeModel,
            eq.Status,
            eq.SerialNumber,
            eq.AssignedOperator,
            eq.CurrentLocation,
            device?.IsActive ?? true,
            device?.EdgeDeviceId,
            connectivity,
            device?.LastHeartbeatAt,
            device?.HeartbeatTimeoutSeconds ?? DefaultHeartbeatTimeoutSeconds,
            totalSensors,
            onlineCount,
            offlineCount);
    }

    internal static EquipmentSensorDto MapSensorDto(
        YardEquipmentSensor sensor,
        int heartbeatTimeoutSeconds,
        DateTimeOffset now)
    {
        var (effStatus, effReason) = ResolveEffectiveSensorStatus(sensor, heartbeatTimeoutSeconds, now);
        Dictionary<string, object>? metrics = null;
        if (!string.IsNullOrWhiteSpace(sensor.MetricsJson))
        {
            try
            {
                metrics = JsonSerializer.Deserialize<Dictionary<string, object>>(sensor.MetricsJson, JsonOptions);
            }
            catch (JsonException)
            {
                metrics = null;
            }
        }

        return new EquipmentSensorDto(
            sensor.Id,
            sensor.EquipmentId,
            sensor.SensorId,
            sensor.SensorType,
            sensor.SensorName,
            sensor.IpOrAddress,
            sensor.Enabled,
            sensor.IsCritical,
            sensor.Status,
            effStatus,
            effReason,
            metrics,
            sensor.LastSuccessfulCheck,
            sensor.LastStatusChangeAt,
            sensor.LastHeartbeatAt);
    }
}
