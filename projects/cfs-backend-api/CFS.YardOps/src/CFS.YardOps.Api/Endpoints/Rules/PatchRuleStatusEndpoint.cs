using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Tasks.DTOs;
using CFS.YardOps.Application.Tasks.Services;
using FastEndpoints;

namespace CFS.YardOps.Api.Endpoints.Rules;

public sealed class PatchRuleStatusApiRequest
{
    public string Id { get; set; } = string.Empty;
    public bool Active { get; set; }
}

public sealed class PatchRuleStatusEndpoint(IRuleService service, IRequestContextAccessor ctx) : Endpoint<PatchRuleStatusApiRequest, RuleDto>
{
    public override void Configure()
    {
        Patch("api/rules/{id}/status");
        Policies("tasks.manage");
        Tags("Rules");
        Summary(s =>
        {
            s.Summary = "Activate or Deactivate rule";
            s.Description = "Modifies active state of a rule. If activating, checks for slot allocation conflicts with other active rules (HTTP 409).";
        });
    }

    public override async Task HandleAsync(PatchRuleStatusApiRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await service.PatchRuleStatusAsync(
            c.ClientId,
            c.SiteId,
            r.Id,
            r.Active,
            c.UserId.ToString(),
            ct);

        await Send.OkAsync(result, ct);
    }
}

