using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Tasks.DTOs;
using CFS.YardOps.Application.Tasks.Services;
using FastEndpoints;

namespace CFS.YardOps.Api.Endpoints.Rules;

public sealed class DuplicateRuleRequest
{
    public string Id { get; set; } = string.Empty;
}

public sealed class DuplicateRuleEndpoint(IRuleService service, IRequestContextAccessor ctx) : Endpoint<DuplicateRuleRequest, RuleDto>
{
    public override void Configure()
    {
        Post("api/rules/{id}/duplicate");
        Policies("tasks.manage");
        Tags("Rules");
        Summary(s =>
        {
            s.Summary = "Duplicate existing rule";
            s.Description = "Copies an existing rule as inactive, named '<name> (Copy)' with a new rule ID.";
            s.Responses[201] = "Rule successfully duplicated";
            s.Responses[404] = "Source rule not found";
        });
    }

    public override async Task HandleAsync(DuplicateRuleRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await service.DuplicateRuleAsync(
            c.ClientId,
            c.SiteId,
            r.Id,
            c.UserId.ToString(),
            ct);

        await Send.CreatedAtAsync<GetRuleByIdEndpoint>(new { id = result.Id }, result, cancellation: ct);
    }
}

