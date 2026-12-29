using System.Text.Json.Serialization;

namespace CFS.YardOps.Application.Equipment.DTOs;

public sealed class EquipmentSensorInput
{
    private string _sensorId = string.Empty;
    private string _sensorType = string.Empty;
    private string _sensorName = string.Empty;
    private string? _ipOrAddress;

    public string SensorId
    {
        get => _sensorId;
        set => _sensorId = value ?? string.Empty;
    }

    [JsonPropertyName("sensor_id")]
    public string? SensorIdSnake
    {
        get => null;
        set { if (!string.IsNullOrWhiteSpace(value)) _sensorId = value; }
    }

    public string SensorType
    {
        get => _sensorType;
        set => _sensorType = value ?? string.Empty;
    }

    [JsonPropertyName("sensor_type")]
    public string? SensorTypeSnake
    {
        get => null;
        set { if (!string.IsNullOrWhiteSpace(value)) _sensorType = value; }
    }

    public string SensorName
    {
        get => _sensorName;
        set => _sensorName = value ?? string.Empty;
    }

    [JsonPropertyName("sensor_name")]
    public string? SensorNameSnake
    {
        get => null;
        set { if (!string.IsNullOrWhiteSpace(value)) _sensorName = value; }
    }

    public string? IpOrAddress
    {
        get => _ipOrAddress;
        set => _ipOrAddress = value;
    }

    [JsonPropertyName("ip_or_address")]
    public string? IpOrAddressSnake
    {
        get => null;
        set { if (!string.IsNullOrWhiteSpace(value)) _ipOrAddress = value; }
    }

    [JsonPropertyName("sensor_ip")]
    public string? SensorIpSnake
    {
        get => null;
        set { if (!string.IsNullOrWhiteSpace(value)) _ipOrAddress = value; }
    }

    public bool Enabled { get; set; } = true;
    public bool IsCritical { get; set; }

    [JsonPropertyName("is_critical")]
    public bool? IsCriticalSnake
    {
        get => null;
        set { if (value.HasValue) IsCritical = value.Value; }
    }
}

public sealed class UpsertEquipmentSensorsRequest
{
    public List<EquipmentSensorInput> Sensors { get; set; } = [];
}

public sealed record EquipmentSensorDto(
    Guid Id,
    string EquipmentId,
    string SensorId,
    string SensorType,
    string SensorName,
    string? IpOrAddress,
    bool Enabled,
    bool IsCritical,
    string Status,
    string EffectiveStatus,
    string? StatusReason,
    Dictionary<string, object>? Metrics,
    DateTimeOffset? LastSuccessfulCheck,
    DateTimeOffset? LastStatusChangeAt,
    DateTimeOffset? LastHeartbeatAt);

public sealed class EquipmentDeviceSensorEventInput
{
    private string _sensorId = string.Empty;
    private string? _sensorType;
    private string? _sensorName;
    private string? _ipOrAddress;
    private string _status = "UNKNOWN";
    private string? _statusReason;
    private DateTimeOffset? _lastSuccessfulCheck;
    private DateTimeOffset? _lastStatusChangeAt;
    private DateTimeOffset? _lastHeartbeatAt;

    public string SensorId
    {
        get => _sensorId;
        set => _sensorId = value ?? string.Empty;
    }

    [JsonPropertyName("sensor_id")]
    public string? SensorIdSnake
    {
        get => null;
        set { if (!string.IsNullOrWhiteSpace(value)) _sensorId = value; }
    }

    public string? SensorType
    {
        get => _sensorType;
        set => _sensorType = value;
    }

    [JsonPropertyName("sensor_type")]
    public string? SensorTypeSnake
    {
        get => null;
        set { if (!string.IsNullOrWhiteSpace(value)) _sensorType = value; }
    }

    public string? SensorName
    {
        get => _sensorName;
        set => _sensorName = value;
    }

    [JsonPropertyName("sensor_name")]
    public string? SensorNameSnake
    {
        get => null;
        set { if (!string.IsNullOrWhiteSpace(value)) _sensorName = value; }
    }

    public string? IpOrAddress
    {
        get => _ipOrAddress;
        set => _ipOrAddress = value;
    }

    [JsonPropertyName("ip_or_address")]
    public string? IpOrAddressSnake
    {
        get => null;
        set { if (!string.IsNullOrWhiteSpace(value)) _ipOrAddress = value; }
    }

    [JsonPropertyName("sensor_ip")]
    public string? SensorIpSnake
    {
        get => null;
        set { if (!string.IsNullOrWhiteSpace(value)) _ipOrAddress = value; }
    }

    public string Status
    {
        get => _status;
        set => _status = value ?? "UNKNOWN";
    }

    public bool Enabled { get; set; } = true;

    public string? StatusReason
    {
        get => _statusReason;
        set => _statusReason = value;
    }

    [JsonPropertyName("status_reason")]
    public string? StatusReasonSnake
    {
        get => null;
        set { if (!string.IsNullOrWhiteSpace(value)) _statusReason = value; }
    }

    public Dictionary<string, object>? Metrics { get; set; }

    public DateTimeOffset? LastSuccessfulCheck
    {
        get => _lastSuccessfulCheck;
        set => _lastSuccessfulCheck = value;
    }

    [JsonPropertyName("last_successful_check")]
    public DateTimeOffset? LastSuccessfulCheckSnake
    {
        get => null;
        set { if (value.HasValue) _lastSuccessfulCheck = value; }
    }

    public DateTimeOffset? LastStatusChangeAt
    {
        get => _lastStatusChangeAt;
        set => _lastStatusChangeAt = value;
    }

    [JsonPropertyName("last_status_change_at")]
    public DateTimeOffset? LastStatusChangeAtSnake
    {
        get => null;
        set { if (value.HasValue) _lastStatusChangeAt = value; }
    }

    public DateTimeOffset? LastHeartbeatAt
    {
        get => _lastHeartbeatAt;
        set => _lastHeartbeatAt = value;
    }

    [JsonPropertyName("last_heartbeat_at")]
    public DateTimeOffset? LastHeartbeatAtSnake
    {
        get => null;
        set { if (value.HasValue) _lastHeartbeatAt = value; }
    }
}

public sealed record RecordEquipmentDeviceEventCommand(
    string EventId,
    string? EquipmentId,
    string DeviceId,
    int? TotalSensors,
    int? SensorsOn,
    int? SensorsOff,
    IReadOnlyList<EquipmentDeviceSensorEventInput> Sensors,
    DateTimeOffset? Timestamp);

public sealed record EquipmentDeviceEventDto(
    Guid Id,
    string EventId,
    string EquipmentId,
    string DeviceId,
    string ConnectivityStatus,
    int TotalSensors,
    int SensorsOn,
    int SensorsOff,
    IReadOnlyList<EquipmentSensorDto> Sensors,
    DateTimeOffset Timestamp,
    DateTimeOffset ReceivedAt);

public sealed record EquipmentDeviceEventsQuery(
    string? EquipmentId = null,
    string? DeviceId = null,
    string? Type = null,
    string? Status = null,
    string? SensorType = null);

public sealed record EquipmentDeviceStatusItemDto(
    string EquipmentId,
    string Type,
    string MakeModel,
    string OperationalStatus,
    bool IsActive,
    string? EdgeDeviceId,
    string ConnectivityStatus,
    DateTimeOffset? LastHeartbeatAt,
    int HeartbeatTimeoutSeconds,
    int TotalSensors,
    int SensorsOnline,
    int SensorsOffline,
    string? LatestEventId,
    DateTimeOffset? LatestEventTimestamp,
    IReadOnlyList<EquipmentSensorDto> Sensors);

public sealed record EquipmentDeviceStatusSummaryDto(
    int TotalEquipment,
    int OnlineCount,
    int DegradedCount,
    int OfflineCount,
    int UnknownCount,
    int TotalSensors,
    int SensorsOnline,
    int SensorsOffline);

public sealed record EquipmentDeviceEventsResponse(
    EquipmentDeviceStatusSummaryDto Summary,
    IReadOnlyList<EquipmentDeviceStatusItemDto> Items);

public sealed record EquipmentDeviceEventHistoryResponse(
    IReadOnlyList<EquipmentDeviceEventDto> Items);
