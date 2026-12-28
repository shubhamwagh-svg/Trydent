using CFS.Gate.Application.GateEvents.Dto;
using MediatR;

namespace CFS.Gate.Application.GateEvents.Query;

public sealed record GetGateCountsQuery(
    Guid? UserId = null,
    DateTimeOffset? Date = null,
    bool? FilterByUser = false,
    DateTimeOffset? From = null,
    DateTimeOffset? To = null
) : IRequest<GateCountsDto>;
