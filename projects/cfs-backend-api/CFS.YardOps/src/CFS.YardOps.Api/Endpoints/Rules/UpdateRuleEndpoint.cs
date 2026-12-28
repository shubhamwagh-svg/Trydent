using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Tasks.DTOs;
using CFS.YardOps.Application.Tasks.Services;
using FastEndpoints;

namespace CFS.YardOps.Api.Endpoints.Rules;

public sealed class UpdateRuleRequest
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = "Container Types";
    public string? Description { get; set; }
    public List<string>? ContainerTypes { get; set; }
    public List<string>? ContainerSizes { get; set; }
    public List<string>? MovementCategories { get; set; }
    public List<string>? SpecialHandling { get; set; }
    public List<string> Blocks { get; set; } = [];
    public Dictionary<string, List<string>>? Slots { get; set; }
    public int GroundSlots { get; set; }
    public string Priority { get; set; } = "Medium";
    public bool Active { get; set; } = true;
    public string? Icon { get; set; }
    public string? Tone { get; set; }

    public SaveRuleRequest ToSaveRequest() => new()
    {
        Name = Name,
        Category = Category,
        Description = Description,
        ContainerTypes = ContainerTypes,
        ContainerSizes = ContainerSizes,
        MovementCategories = MovementCategories,
        SpecialHandling = SpecialHandling,
        Blocks = Blocks,
        Slots = Slots,
        GroundSlots = GroundSlots,
        Priority = Priority,
        Active = Active,
        Icon = Icon,
        Tone = Tone
    };
}

public sealed class UpdateRuleEndpoint(IRuleService service, IRequestContextAccessor ctx) : Endpoint<UpdateRuleRequest, RuleDto>
{
    public override void Configure()
    {
        Put("api/rules/{id}");
        Policies("tasks.manage");
        Tags("Rules");
        Summary(s =>
        {
            s.Summary = "Edit existing rule";
            s.Description = "Updates an existing rule. Validates name uniqueness (HTTP 409) and slot double-allocation conflict (HTTP 409).";
            s.Responses[200] = "Rule successfully updated";
            s.Responses[400] = "Validation error";
            s.Responses[404] = "Rule not found";
            s.Responses[409] = "Rule name conflict or slot double-allocation conflict";
        });
    }

    public override async Task HandleAsync(UpdateRuleRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await service.UpdateRuleAsync(
            c.ClientId,
            c.SiteId,
            r.Id,
            r.ToSaveRequest(),
            c.UserId.ToString(),
            ct);

        await Send.OkAsync(result, ct);
    }
}

