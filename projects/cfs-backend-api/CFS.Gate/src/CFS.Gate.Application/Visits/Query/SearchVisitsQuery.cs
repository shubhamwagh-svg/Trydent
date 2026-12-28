using CFS.Gate.Application.Common.Models;
using CFS.Gate.Application.Visits.Dto;
using MediatR;

namespace CFS.Gate.Application.Visits.Query;

public sealed record SearchVisitsQuery(
    string? VisitNumber,
    string? ContainerNumber,
    string? TruckNumber,
    string? Status,
    DateTimeOffset? From,
    DateTimeOffset? To,
    int Page = 1,
    int PageSize = 50,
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
    string? Sort = null) : IRequest<PagedResult<VisitListItemDto>>;

