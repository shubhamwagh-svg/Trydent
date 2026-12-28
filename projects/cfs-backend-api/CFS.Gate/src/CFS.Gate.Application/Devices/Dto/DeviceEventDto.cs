using System.Text.Json.Serialization;

namespace CFS.Gate.Application.Devices.Dto;

public sealed record DeviceCameraInput(
    [property: JsonPropertyName("camera_id")] string CameraId,
    [property: JsonPropertyName("camera_name")] string CameraName,
    [property: JsonPropertyName("camera_ip")] string CameraIp,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("enabled")] bool Enabled,
    [property: JsonPropertyName("last_successful_check")] DateTimeOffset? LastSuccessfulCheck,
    [property: JsonPropertyName("last_status_change_at")] DateTimeOffset? LastStatusChangeAt,
    [property: JsonPropertyName("last_heartbeat_at")] DateTimeOffset? LastHeartbeatAt);

public sealed record DeviceEventResponseDto(
    Guid Id,
    string EventId,
    string DeviceId,
    string Location,
    int TotalCameras,
    int CamerasOn,
    int CamerasOff,
    IReadOnlyList<DeviceCameraInput> Cameras,
    DateTimeOffset Timestamp,
    DateTimeOffset ReceivedAt);

public sealed record DeviceEventSearchCriteria(
    string? DeviceId,
    string? Location,
    string? EventId,
    DateTimeOffset? From,
    DateTimeOffset? To);
