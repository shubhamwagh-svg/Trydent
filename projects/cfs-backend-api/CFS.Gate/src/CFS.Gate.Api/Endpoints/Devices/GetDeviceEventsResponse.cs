using System.Text.Json.Serialization;

namespace CFS.Gate.Api.Endpoints.Devices;

public sealed record GetDeviceEventsResponse(
    [property: JsonPropertyName("items")] IReadOnlyList<RecordDeviceEventResponse> Items);
