using CFS.Gate.Application.Common.Models;
using MediatR;

namespace CFS.Gate.Application.Features.GatePasses.Queries.GetGatePasses;

public sealed record GetGatePassesQuery(GatePassSearchCriteria Criteria)
    : IRequest<PagedResult<GatePassListItemDto>>;
