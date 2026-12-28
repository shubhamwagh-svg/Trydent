using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Tasks.Services;
using FastEndpoints;

namespace CFS.YardOps.Api.Endpoints.Rules;

public sealed class DeleteRuleRequest
{
    public string Id { get; set; } = string.Empty;
}

public sealed class DeleteRuleEndpoint(IRuleService service, IRequestContextAccessor ctx) : Endpoint<DeleteRuleRequest>
{
    public override void Configure()
    {
        Delete("api/rules/{id}");
        Policies("tasks.manage");
        Tags("Rules");
        Summary(s =>
        {
            s.Summary = "Delete a rule";
            s.Description = "Removes a rule after user confirmation.";
            s.Responses[204] = "Rule deleted";
            s.Responses[404] = "Rule not found";
        });
    }

    public override async Task HandleAsync(DeleteRuleRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        await service.DeleteRuleAsync(c.ClientId, c.SiteId, r.Id, c.UserId.ToString(), ct);
        await Send.NoContentAsync(ct);
    }
}

