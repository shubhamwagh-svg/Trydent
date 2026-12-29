using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Tasks.DTOs;
using CFS.YardOps.Application.Tasks.Services;
using FastEndpoints;

namespace CFS.YardOps.Api.Endpoints.Rules;

public sealed class GetRuleByIdRequest
{
    public string Id { get; set; } = string.Empty;
}

public sealed class GetRuleByIdEndpoint(IRuleService service, IRequestContextAccessor ctx) : Endpoint<GetRuleByIdRequest, RuleDto>
{
    public override void Configure()
    {
        Get("api/rules/{id}");
        Policies("tasks.view");
        Tags("Rules");
        Summary(s =>
        {
            s.Summary = "Get full rule details by ID";
            s.Description = "Returns the complete rule definition including selected slots for the View Details popup and Edit form.";
        });
    }

    public override async Task HandleAsync(GetRuleByIdRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await service.GetRuleByIdAsync(c.ClientId, c.SiteId, r.Id, ct);
        await Send.OkAsync(result, ct);
    }
}

