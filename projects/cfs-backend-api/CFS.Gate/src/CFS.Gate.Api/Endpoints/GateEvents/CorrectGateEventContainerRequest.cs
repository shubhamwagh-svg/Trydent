namespace CFS.Gate.Api.Endpoints.GateEvents;

public sealed class CorrectGateEventContainerRequest
{
    public Guid EventId { get; set; }
    public string OriginalContainerNumber { get; set; } = null!;
    public string CorrectedContainerNumber { get; set; } = null!;
    public string? GatePassNumber { get; set; }
    public string? Remarks { get; set; }
}
