namespace CFS.Gate.Application.GateEvents.Dto;

public sealed record CorrectGateEventContainerResponse(
    Guid EventId,
    string VisitId,
    string OriginalContainerNumber,
    string CorrectedContainerNumber,
    bool IsGatePassCreated,
    string? MatchedGatePassNumber,
    string Status,
    string Message);
