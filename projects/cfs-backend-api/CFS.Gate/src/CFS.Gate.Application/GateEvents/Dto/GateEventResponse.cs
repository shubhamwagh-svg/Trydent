namespace CFS.Gate.Application.GateEvents.Dto;

public sealed record ContainerFuzzySuggestionDto(
    string OriginalOcrNumber,
    string SuggestedContainerNumber,
    string GatePassNumber,
    Guid GatePassId,
    int EditDistance,
    decimal SimilarityPercentage);

public sealed record ContainerVerificationStatusDto(
    string ContainerNumber,
    bool IsGatePassCreated,
    string? GatePassNumber = null,
    ContainerFuzzySuggestionDto? Suggestion = null);

public sealed record GateInTaskStatusDto(
    string ContainerNumber,
    bool IsTaskCreated,
    string? TaskId = null,
    bool UsedFallback = false,
    string? ErrorMessage = null);

public sealed record GateEventResponse(
    Guid VisitDatabaseId,
    string VisitId,
    Guid EventId,
    string SourceEventId,
    string EventType,
    DateTimeOffset CapturedAt,
    IReadOnlyList<ImageSummaryDto> Images,
    bool IsGatePassCreated = false,
    string? AlertStatus = null,
    string? AlertMessage = null,
    IReadOnlyList<ContainerVerificationStatusDto>? ContainerStatuses = null,
    IReadOnlyList<ContainerFuzzySuggestionDto>? Suggestions = null,
    bool? IsTaskCreated = null,
    string? TaskCreationError = null,
    IReadOnlyList<GateInTaskStatusDto>? TaskStatuses = null);
