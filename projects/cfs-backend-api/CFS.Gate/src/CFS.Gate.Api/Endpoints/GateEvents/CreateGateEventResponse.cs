namespace CFS.Gate.Api.Endpoints.GateEvents;

public sealed record ContainerFuzzySuggestionResponse(
    string OriginalOcrNumber,
    string SuggestedContainerNumber,
    string GatePassNumber,
    Guid GatePassId,
    int EditDistance,
    decimal SimilarityPercentage);

public sealed record ContainerGatePassStatusResponse(
    string ContainerNumber,
    bool IsGatePassCreated,
    string? GatePassNumber = null,
    ContainerFuzzySuggestionResponse? Suggestion = null);

public sealed record GateInTaskStatusResponse(
    string ContainerNumber,
    bool IsTaskCreated,
    string? TaskId = null,
    bool UsedFallback = false,
    string? ErrorMessage = null);

public sealed record CreateGateEventResponse(
    Guid VisitDatabaseId,
    string VisitId,
    Guid EventId,
    string SourceEventId,
    string EventType,
    DateTimeOffset CapturedAt,
    IReadOnlyList<GateEventImageDto> Images,
    bool IsGatePassCreated = false,
    string? AlertStatus = null,
    string? AlertMessage = null,
    IReadOnlyList<ContainerGatePassStatusResponse>? ContainerStatuses = null,
    IReadOnlyList<ContainerFuzzySuggestionResponse>? Suggestions = null,
    bool? IsTaskCreated = null,
    string? TaskCreationError = null,
    IReadOnlyList<GateInTaskStatusResponse>? TaskStatuses = null);
