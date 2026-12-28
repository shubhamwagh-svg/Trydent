using CFS.YardOps.Domain.Enums;
using MediatR;

namespace CFS.YardOps.Application.YardEvents;

public sealed record ListYardEventsQuery(
    string? ContainerNumber = null,
    string? VisitId = null,
    string? EventType = null,
    int? Limit = null,
    YardEventStatus? EventStatus = null,
    bool ExcludeUnknown = false,
    bool ExcludeGateOut = false,
    bool DistinctByContainer = false,
    bool OnlyLiveInYard = false,
    bool IncludeImages = true
) : IRequest<IReadOnlyList<YardEventDto>>;

public sealed record ListYardEventsPagedResult(
    IReadOnlyList<YardEventDto> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages);

public sealed record ListYardEventsPagedQuery(
    string? ContainerNumber = null,
    string? VisitId = null,
    string? EventType = null,
    int Page = 1,
    int PageSize = 25,
    string? Search = null,
    string? Detected = null,
    bool IncludeImages = true,
    string? ContainerNo = null,
    string? Size = null,
    string? Spot = null,
    string? Tier = null,
    string? Confidence = null,
    DateTimeOffset? From = null,
    DateTimeOffset? To = null
) : IRequest<ListYardEventsPagedResult>;
