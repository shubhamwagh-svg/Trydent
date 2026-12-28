namespace CFS.Gate.Application.Visits.Dto;

public sealed record VisitSearchCriteria(
    string? VisitNumber,
    string? ContainerNumber,
    string? TruckNumber,
    string? Status,
    DateTimeOffset? From,
    DateTimeOffset? To,
    int Page,
    int PageSize,
    Guid? CreatedByUserId = null,
    string? EventType = null,
    bool IncludeImages = false,
    DateTimeOffset? EventFrom = null,
    DateTimeOffset? EventTo = null,
    string? Search = null,
    string? GateStatus = null,
    string? Size = null,
    decimal? MinConfidence = null,
    decimal? MaxConfidence = null,
    string? ExceptionType = null,
    string? Sort = null);

