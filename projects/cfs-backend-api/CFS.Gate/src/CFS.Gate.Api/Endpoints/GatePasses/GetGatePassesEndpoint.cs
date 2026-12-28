using CFS.Gate.Application.Features.GatePasses.Queries.GetGatePasses;
using FastEndpoints;
using MediatR;

namespace CFS.Gate.Api.Endpoints.GatePasses;

public sealed class GetGatePassesEndpoint(ISender sender)
    : Endpoint<GetGatePassesRequest, GetGatePassesResponse>
{
    public override void Configure()
    {
        Get("gate-passes");
        AuthSchemes("Bearer");
        Policies("gate.visits.read|inventory.read");
        Tags("GatePasses");
        Summary(s =>
        {
            s.Summary = "Get all gate passes with filtering, sorting, and pagination";
            s.Description = "Returns a paged collection of gate passes for the authenticated site/client. Supports filtering by container number, gate pass number, status, gate type, container type, movement category, special handling, date range, and text search.";
        });
    }

    public override async Task HandleAsync(GetGatePassesRequest request, CancellationToken ct)
    {
        var criteria = new GatePassSearchCriteria(
            request.Page,
            request.PageSize,
            request.Search,
            request.ContainerNumber,
            request.GatePassNumber,
            request.GateType,
            request.Status,
            request.ContainerType,
            request.MovementCategory,
            request.SpecialHandling,
            request.From,
            request.To,
            request.Sort);

        var result = await sender.Send(new GetGatePassesQuery(criteria), ct);
        await Send.OkAsync(GetGatePassesResponse.FromPagedResult(result), ct);
    }
}
