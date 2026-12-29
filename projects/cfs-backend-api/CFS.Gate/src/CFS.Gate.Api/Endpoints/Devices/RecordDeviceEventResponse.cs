using System.Text.Json.Serialization;
using CFS.Gate.Application.Devices.Dto;

namespace CFS.Gate.Api.Endpoints.Devices;

public sealed record RecordDeviceEventResponse(
    [property: JsonPropertyName("id")] Guid Id,
    [property: JsonPropertyName("event_id")] string EventId,
    [property: JsonPropertyName("device_id")] string DeviceId,
    [property: JsonPropertyName("location")] string Location,
    [property: JsonPropertyName("total_cameras")] int TotalCameras,
    [property: JsonPropertyName("cameras_on")] int CamerasOn,
    [property: JsonPropertyName("cameras_off")] int CamerasOff,
    [property: JsonPropertyName("cameras")] IReadOnlyList<DeviceCameraInput> Cameras,
    [property: JsonPropertyName("timestamp")] DateTimeOffset Timestamp,
    [property: JsonPropertyName("received_at")] DateTimeOffset ReceivedAt);
