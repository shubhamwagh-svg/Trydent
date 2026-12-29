using CFS.Gate.Application.Common.Models;
using CFS.Gate.Application.Features.GatePasses.Queries.GetGatePasses;

namespace CFS.Gate.Api.Endpoints.GatePasses;

public sealed record GetGatePassesResponse(
    IReadOnlyList<GatePassListItemDto> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages)
{
    public static GetGatePassesResponse FromPagedResult(PagedResult<GatePassListItemDto> result) =>
        new(result.Items, result.Page, result.PageSize, result.TotalCount, result.TotalPages);
}
