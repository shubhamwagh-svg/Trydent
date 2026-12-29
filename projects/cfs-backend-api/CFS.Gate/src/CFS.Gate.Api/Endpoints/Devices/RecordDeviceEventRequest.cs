using System.Text.Json.Serialization;
using CFS.Gate.Application.Devices.Dto;

namespace CFS.Gate.Api.Endpoints.Devices;

public sealed class RecordDeviceEventRequest
{
    [JsonPropertyName("event_id")]
    public string EventId { get; set; } = string.Empty;

    [JsonPropertyName("device_id")]
    public string DeviceId { get; set; } = string.Empty;

    [JsonPropertyName("location")]
    public string Location { get; set; } = string.Empty;

    [JsonPropertyName("total_cameras")]
    public int TotalCameras { get; set; }

    [JsonPropertyName("cameras_on")]
    public int CamerasOn { get; set; }

    [JsonPropertyName("cameras_off")]
    public int CamerasOff { get; set; }

    [JsonPropertyName("cameras")]
    public IReadOnlyList<DeviceCameraInput> Cameras { get; set; } = [];

    [JsonPropertyName("timestamp")]
    public DateTimeOffset Timestamp { get; set; }
}
