using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Tasks.DTOs;
using CFS.YardOps.Application.Tasks.Services;
using FastEndpoints;

namespace CFS.YardOps.Api.Endpoints.Rules;

public sealed class GetRulesByParkingLocationRequest
{
    public string Location { get; set; } = string.Empty;
}

public sealed class GetRulesByParkingLocationEndpoint(IRuleService service, IRequestContextAccessor ctx) : Endpoint<GetRulesByParkingLocationRequest, IReadOnlyList<RuleSummaryDto>>
{
    public override void Configure()
    {
        Get("api/rules/by-parking-location/{location}");
        Policies("tasks.view");
        Tags("Rules");
        Summary(s =>
        {
            s.Summary = "Get active rules reserving a parking location";
            s.Description = "Returns active rules that reserve a location (e.g. F-1-A). Used by Create Task to show which rule a typed destination falls under. Returns empty array if none holds it, or 400 for a malformed location.";
        });
    }

    public override async Task HandleAsync(GetRulesByParkingLocationRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await service.GetRulesByParkingLocationAsync(c.ClientId, c.SiteId, r.Location, ct);
        await Send.OkAsync(result, ct);
    }
}
