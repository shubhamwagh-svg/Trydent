using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Tasks.DTOs;
using CFS.YardOps.Application.Tasks.Services;
using FastEndpoints;

namespace CFS.YardOps.Api.Endpoints.Rules;

public sealed class CreateRuleEndpoint(IRuleService service, IRequestContextAccessor ctx) : Endpoint<SaveRuleRequest, RuleDto>
{
    public override void Configure()
    {
        Post("api/rules");
        Policies("tasks.manage");
        Tags("Rules");
        Summary(s =>
        {
            s.Summary = "Add new rule";
            s.Description = "Creates a new yard allocation rule. Validates name uniqueness (HTTP 409) and slot conflicts with active rules (HTTP 409).";
            s.Responses[201] = "Rule successfully created";
            s.Responses[400] = "Validation error";
            s.Responses[409] = "Rule name conflict or slot double-allocation conflict";
        });
    }

    public override async Task HandleAsync(SaveRuleRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await service.CreateRuleAsync(
            c.ClientId,
            c.SiteId,
            r,
            c.UserId.ToString(),
            ct);

        await Send.CreatedAtAsync<GetRuleByIdEndpoint>(new { id = result.Id }, result, cancellation: ct);
    }
}

