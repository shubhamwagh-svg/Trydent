using System.Text.Json.Serialization;

namespace CFS.Gate.Application.GateEvents.Dto;

public sealed record GateCountsSeriesPointDto(
    [property: JsonPropertyName("at")] string At,
    [property: JsonPropertyName("gateIn")] int GateIn,
    [property: JsonPropertyName("gateOut")] int GateOut,
    [property: JsonPropertyName("inYard")] int InYard = 0);

public sealed record GateCountsSeriesResponse(
    [property: JsonPropertyName("bucket")] string Bucket,
    [property: JsonPropertyName("items")] IReadOnlyList<GateCountsSeriesPointDto> Items);
