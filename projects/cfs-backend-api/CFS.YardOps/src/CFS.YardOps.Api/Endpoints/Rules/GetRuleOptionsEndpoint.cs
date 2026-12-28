using CFS.YardOps.Application.Tasks.DTOs;
using CFS.YardOps.Application.Tasks.Services;
using FastEndpoints;

namespace CFS.YardOps.Api.Endpoints.Rules;

public sealed class GetRuleOptionsEndpoint(IRuleService service) : EndpointWithoutRequest<RuleOptionsDto>
{
    public override void Configure()
    {
        Get("api/rules/options");
        Policies("tasks.view");
        Tags("Rules");
        Summary(s =>
        {
            s.Summary = "Get master data options for rules";
            s.Description = "Returns the 5 master data lists: containerTypes, containerSizes, movementCategories, specialHandling, and priorities.";
        });
    }

    public override Task HandleAsync(CancellationToken ct)
    {
        var result = service.GetRuleOptions();
        return Send.OkAsync(result, ct);
    }
}

