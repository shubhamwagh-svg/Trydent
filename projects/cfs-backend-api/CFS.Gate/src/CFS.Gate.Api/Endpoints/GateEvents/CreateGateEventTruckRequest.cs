using System.Text.Json.Serialization;

namespace CFS.Gate.Api.Endpoints.GateEvents;

public sealed class CreateGateEventTruckRequest
{
    [JsonPropertyName("TruckNumber")]
    public string TruckNumber { get; set; } = string.Empty;

    [JsonPropertyName("TruckConfidence")]
    public decimal? TruckConfidence { get; set; }
}
