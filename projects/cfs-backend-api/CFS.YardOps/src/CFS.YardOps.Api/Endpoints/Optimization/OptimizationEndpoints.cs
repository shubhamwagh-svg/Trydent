using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Tasks.DTOs;
using CFS.YardOps.Application.Tasks.Services;
using CFS.YardOps.Domain.Enums;
using FastEndpoints;

namespace CFS.YardOps.Api.Endpoints.Optimization;

public sealed class RecommendationsRequest
{
    public string ContainerNo { get; set; } = string.Empty;
    public string Type { get; set; } = "DROP";
    public string Priority { get; set; } = "MEDIUM";
    public string? Cycle { get; set; }
}

public sealed class RecommendationsEndpoint(ITaskService service, IRequestContextAccessor ctx) : Endpoint<RecommendationsRequest, RecommendationResponseDto>
{
    public override void Configure()
    {
        Post("api/tasks/recommendations");
        Policies("tasks.view|tasks.manage");
        Tags("Optimization");
        Summary(s =>
        {
            s.Summary = "Get suggested destination slot and ranked alternatives";
            s.Description = "Uses AI recommendation engine with weighted criteria from settings to recommend the best yard slot.";
        });
    }

    public override async Task HandleAsync(RecommendationsRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var type = Enum.TryParse<TaskType>(r.Type, true, out var t) ? t : TaskType.DROP;
        var priority = Enum.TryParse<TaskPriority>(r.Priority, true, out var p) ? p : TaskPriority.MEDIUM;

        var result = await service.GetRecommendationsAsync(c.ClientId, c.SiteId, r.ContainerNo, type, priority, ct, r.Cycle);
        await Send.OkAsync(result, ct);
    }
}

public sealed class GetTaskOptimizationRequest
{
    public string Id { get; set; } = string.Empty;
}

public sealed class GetTaskOptimizationEndpoint(ITaskService service, IRequestContextAccessor ctx) : Endpoint<GetTaskOptimizationRequest, TaskOptimizationBreakdownDto>
{
    public override void Configure()
    {
        Get("api/tasks/{id}/optimization");
        Policies("tasks.view");
        Tags("Optimization");
        Summary(s =>
        {
            s.Summary = "Score breakdown for task destination";
            s.Description = "Returns the 7-factor weighted score breakdown behind the chosen destination slot.";
        });
    }

    public override async Task HandleAsync(GetTaskOptimizationRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await service.GetTaskOptimizationAsync(c.ClientId, c.SiteId, r.Id, ct);
        await Send.OkAsync(result, ct);
    }
}

public sealed class RerunTaskOptimizationRequest
{
    public string Id { get; set; } = string.Empty;
}

public sealed class RerunTaskOptimizationEndpoint(ITaskService service, IRequestContextAccessor ctx) : Endpoint<RerunTaskOptimizationRequest, RecommendationResponseDto>
{
    public override void Configure()
    {
        Post("api/tasks/{id}/optimization/rerun");
        Policies("tasks.manage");
        Tags("Optimization");
        Summary(s =>
        {
            s.Summary = "Re-run destination recommendation engine";
            s.Description = "Re-evaluates available slots in real time and returns refreshed suggestions.";
        });
    }

    public override async Task HandleAsync(RerunTaskOptimizationRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await service.RerunTaskOptimizationAsync(c.ClientId, c.SiteId, r.Id, ct);
        await Send.OkAsync(result, ct);
    }
}

public sealed class ApplyTaskOptimizationRequest
{
    public string Id { get; set; } = string.Empty;
    public string? Slot { get; set; }
}

public sealed class ApplyTaskOptimizationEndpoint(ITaskService service, IRequestContextAccessor ctx) : Endpoint<ApplyTaskOptimizationRequest, TaskDto>
{
    public override void Configure()
    {
        Post("api/tasks/{id}/optimization/apply");
        Policies("tasks.manage");
        Tags("Optimization");
        Summary(s =>
        {
            s.Summary = "Set recommended slot as task destination";
            s.Description = "Applies the chosen or top-ranked recommended slot as the task destination.";
        });
    }

    public override async Task HandleAsync(ApplyTaskOptimizationRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await service.ApplyTaskOptimizationAsync(c.ClientId, c.SiteId, r.Id, r.Slot, c.UserId.ToString(), ct);
        await Send.OkAsync(result, ct);
    }
}

public sealed class ScoreSlotEndpoint(ITaskService service, IRequestContextAccessor ctx) : Endpoint<SlotScoreRequest, SuggestedSlotRecommendationDto>
{
    public override void Configure()
    {
        Post("api/tasks/optimization/score");
        Policies("tasks.view|tasks.manage");
        Tags("Optimization");
        Summary(s =>
        {
            s.Summary = "Score breakdown for a specific slot";
            s.Description = "Returns the 7-factor weighted score breakdown and suitability label for a candidate slot. Returns 400 SLOT_INVALID if slot is unavailable.";
        });
    }

    public override async Task HandleAsync(SlotScoreRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await service.ScoreSlotAsync(c.ClientId, c.SiteId, r.ContainerNo, r.Type, r.Slot, ct);
        await Send.OkAsync(result, ct);
    }
}

