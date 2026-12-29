using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Tasks.DTOs;
using CFS.YardOps.Application.Tasks.Services;
using FastEndpoints;

namespace CFS.YardOps.Api.Endpoints.Rules;

public sealed class GetRulesRequest
{
    public string? Category { get; set; }
    public string? Status { get; set; }
    public string? Block { get; set; }
    public string? Q { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 25;
}

public sealed class GetRulesEndpoint(IRuleService service, IRequestContextAccessor ctx) : Endpoint<GetRulesRequest, RulesListResponse>
{
    public override void Configure()
    {
        Get("api/rules");
        Policies("tasks.view");
        Tags("Rules");
        Summary(s =>
        {
            s.Summary = "List rule cards with tab counts and filters";
            s.Description = "Returns rule cards filtered by category, status (active/inactive), block, and search query. Ordered newest first.";
        });
    }

    public override async Task HandleAsync(GetRulesRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await service.GetRulesAsync(
            c.ClientId,
            c.SiteId,
            r.Category,
            r.Status,
            r.Block,
            r.Q,
            r.Page,
            r.PageSize,
            ct);

        await Send.OkAsync(result, ct);
    }
}

