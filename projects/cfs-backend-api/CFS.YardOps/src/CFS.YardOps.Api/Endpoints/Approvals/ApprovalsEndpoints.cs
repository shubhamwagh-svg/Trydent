using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Tasks.DTOs;
using CFS.YardOps.Application.Tasks.Services;
using CFS.YardOps.Domain.Enums;
using FastEndpoints;

namespace CFS.YardOps.Api.Endpoints.Approvals;

public sealed class CreateApprovalRequest
{
    public string ContainerNo { get; set; } = string.Empty;
    public string ToSlot { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
    public string Type { get; set; } = "DROP";
    public string Priority { get; set; } = "MEDIUM";
    public string? EquipmentId { get; set; }
    public DateTimeOffset Due { get; set; }
}

public sealed class CreateApprovalEndpoint(ITaskService service, IRequestContextAccessor ctx) : Endpoint<CreateApprovalRequest, CreateApprovalResponseDto>
{
    public override void Configure()
    {
        Post("api/approvals");
        Policies("spot-requests.manage|tasks.manage");
        Tags("Approvals");
        Summary(s =>
        {
            s.Summary = "Request approval to move a held container";
            s.Description = "Creates a pending approval request and a linked task in ON_HOLD status.";
        });
    }

    public override async Task HandleAsync(CreateApprovalRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var type = Enum.TryParse<TaskType>(r.Type, true, out var t) ? t : TaskType.DROP;
        var priority = Enum.TryParse<TaskPriority>(r.Priority, true, out var p) ? p : TaskPriority.MEDIUM;

        var result = await service.CreateApprovalAsync(
            c.ClientId,
            c.SiteId,
            c.UserId.ToString(),
            r.ContainerNo,
            r.ToSlot,
            r.Reason,
            type,
            priority,
            r.EquipmentId,
            r.Due,
            ct);

        await Send.OkAsync(result, ct);
    }
}

public sealed class GetApprovalsRequest
{
    public string? Status { get; set; }
}

public sealed class GetApprovalsEndpoint(ITaskService service, IRequestContextAccessor ctx) : Endpoint<GetApprovalsRequest, IReadOnlyList<ApprovalDto>>
{
    public override void Configure()
    {
        Get("api/approvals");
        Policies("spot-requests.view|tasks.view");
        Tags("Approvals");
        Summary(s =>
        {
            s.Summary = "List approval queue";
            s.Description = "Returns approval requests filtered by status (default all or PENDING).";
        });
    }

    public override async Task HandleAsync(GetApprovalsRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        ApprovalStatus? status = Enum.TryParse<ApprovalStatus>(r.Status, true, out var st) ? st : null;
        var result = await service.GetApprovalsAsync(c.ClientId, c.SiteId, status, ct);
        await Send.OkAsync(result, ct);
    }
}

public sealed class ApprovalActionRequest
{
    public Guid Id { get; set; }
}

public sealed class ApproveApprovalEndpoint(ITaskService service, IRequestContextAccessor ctx) : Endpoint<ApprovalActionRequest, ApprovalDto>
{
    public override void Configure()
    {
        Post("api/approvals/{id}/approve");
        Policies("spot-requests.manage|tasks.manage");
        Tags("Approvals");
        Summary(s =>
        {
            s.Summary = "Approve movement request";
            s.Description = "Approves request and moves linked task from ON_HOLD to UNASSIGNED.";
        });
    }

    public override async Task HandleAsync(ApprovalActionRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await service.ApproveApprovalAsync(c.ClientId, c.SiteId, r.Id, c.UserId.ToString(), ct);
        await Send.OkAsync(result, ct);
    }
}

public sealed class RejectApprovalBody
{
    public Guid Id { get; set; }
    public string? Reason { get; set; }
}

public sealed class RejectApprovalEndpoint(ITaskService service, IRequestContextAccessor ctx) : Endpoint<RejectApprovalBody, ApprovalDto>
{
    public override void Configure()
    {
        Post("api/approvals/{id}/reject");
        Policies("spot-requests.manage|tasks.manage");
        Tags("Approvals");
        Summary(s =>
        {
            s.Summary = "Reject movement request";
            s.Description = "Rejects request with reason and cancels the pending task.";
        });
    }

    public override async Task HandleAsync(RejectApprovalBody r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await service.RejectApprovalAsync(c.ClientId, c.SiteId, r.Id, c.UserId.ToString(), r.Reason, ct);
        await Send.OkAsync(result, ct);
    }
}

