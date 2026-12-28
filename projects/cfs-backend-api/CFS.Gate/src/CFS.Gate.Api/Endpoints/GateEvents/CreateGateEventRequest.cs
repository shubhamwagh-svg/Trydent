using System.Text.Json.Serialization;

namespace CFS.Gate.Api.Endpoints.GateEvents;

public sealed class CreateGateEventRequest
{
    [JsonPropertyName("VisitId")]
    public string VisitId { get; set; } = string.Empty;

    [JsonPropertyName("EventType")]
    public string EventType { get; set; } = string.Empty;

    [JsonPropertyName("DeviceId")]
    public string DeviceId { get; set; } = string.Empty;

    [JsonPropertyName("CapturedAt")]
    public DateTimeOffset CapturedAt { get; set; }

    [JsonPropertyName("Containers")]
    public IReadOnlyList<CreateGateEventContainerRequest>? Containers { get; set; }

    [JsonPropertyName("container")]
    public CreateGateEventContainerRequest? Container { get; set; }

    public IReadOnlyList<CreateGateEventContainerRequest> GetResolvedContainers()
    {
        if (Containers != null && Containers.Count > 0)
            return Containers;

        if (Container != null)
            return [Container];

        return [];
    }

    [JsonPropertyName("Truck")]
    public CreateGateEventTruckRequest Truck { get; set; } = null!;

    [JsonPropertyName("Driver")]
    public CreateGateEventDriverRequest? Driver { get; set; }
}
