using System.Text.Json.Serialization;

namespace CFS.Gate.Api.Endpoints.GateEvents;

public sealed class AttachGateEventImagesRequest
{
    public Guid EventId { get; set; }

    [JsonPropertyName("Containers")]
    public IReadOnlyList<CreateGateEventContainerRequest> Containers { get; set; } = [];
}
