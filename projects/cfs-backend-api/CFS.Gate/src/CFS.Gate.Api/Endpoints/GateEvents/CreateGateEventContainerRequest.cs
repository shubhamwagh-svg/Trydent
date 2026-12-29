using System.Text.Json.Serialization;

namespace CFS.Gate.Api.Endpoints.GateEvents;

public sealed class CreateGateEventContainerRequest
{
    [JsonPropertyName("ContainerNumber")]
    public string ContainerNumber { get; set; } = string.Empty;

    [JsonPropertyName("ContainerNumberConfidence")]
    public decimal? ContainerNumberConfidence { get; set; }

    [JsonPropertyName("Size")]
    public string? Size { get; set; }

    [JsonPropertyName("Position")]
    public string? Position { get; set; }

    [JsonPropertyName("Images")]
    public IReadOnlyList<CreateGateEventImageRequest> Images { get; set; } = [];

    [JsonPropertyName("damageFlag")]
    public bool DamageFlag { get; set; }

    [JsonPropertyName("location")]
    public string? Location { get; set; }

    [JsonPropertyName("gateType")]
    public string? GateType { get; set; }

    [JsonPropertyName("containerType")]
    public string? ContainerType { get; set; }

    [JsonPropertyName("importType")]
    public string? ImportType { get; set; }

    [JsonPropertyName("igmNumber")]
    public string? IgmNumber { get; set; }

    [JsonPropertyName("itemNumber")]
    public string? ItemNumber { get; set; }

    [JsonPropertyName("hazardous")]
    public bool Hazardous { get; set; }

    [JsonPropertyName("onHold")]
    public bool OnHold { get; set; }

    [JsonPropertyName("buffer")]
    public bool Buffer { get; set; }

    [JsonPropertyName("machine")]
    public string? Machine { get; set; }

    [JsonPropertyName("trailerNumber")]
    public string? TrailerNumber { get; set; }

    [JsonPropertyName("sealNo")]
    public string? SealNo { get; set; }

    [JsonPropertyName("notes")]
    public string? Notes { get; set; }
}
