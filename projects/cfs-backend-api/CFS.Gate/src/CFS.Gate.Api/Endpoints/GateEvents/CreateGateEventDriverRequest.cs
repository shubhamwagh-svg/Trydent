using System.Text.Json.Serialization;

namespace CFS.Gate.Api.Endpoints.GateEvents;

public sealed class CreateGateEventDriverRequest
{
    [JsonPropertyName("DriverName")]
    public string? DriverName { get; set; }

    [JsonPropertyName("DriverId")]
    public string? DriverId { get; set; }

    [JsonPropertyName("DriverMobile")]
    public string? DriverMobile { get; set; }

    [JsonPropertyName("Transporter")]
    public string? Transporter { get; set; }
}
