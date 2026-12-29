using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Tasks.DTOs;
using CFS.YardOps.Application.Tasks.Services;
using FastEndpoints;

namespace CFS.YardOps.Api.Endpoints.Audit;

public sealed class GetTaskAuditRequest
{
    public string Id { get; set; } = string.Empty;
}

public sealed class GetTaskAuditEndpoint(ITaskService service, IRequestContextAccessor ctx) : Endpoint<GetTaskAuditRequest, IReadOnlyList<AuditLogDto>>
{
    public override void Configure()
    {
        Get("api/tasks/{id}/audit");
        Policies("tasks.view");
        Tags("Audit");
        Summary(s =>
        {
            s.Summary = "Get task audit history";
            s.Description = "Returns audit timeline for the specified task.";
        });
    }

    public override async Task HandleAsync(GetTaskAuditRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await service.GetTaskAuditAsync(c.ClientId, c.SiteId, r.Id, ct);
        await Send.OkAsync(result, ct);
    }
}

public sealed class GetAdminAuditRequest
{
    public string? Entity { get; set; } = "task";
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 25;
    public DateTimeOffset? From { get; set; }
    public DateTimeOffset? To { get; set; }
}

public sealed class GetAdminAuditEndpoint(ITaskService service, IRequestContextAccessor ctx) : Endpoint<GetAdminAuditRequest, AdminAuditPagedResponse>
{
    public override void Configure()
    {
        Get("api/audit");
        Policies("tasks.view|sa.audit-logs.view");
        Tags("Audit");
        Summary(s =>
        {
            s.Summary = "Get system audit logs";
            s.Description = "Returns system audit trail filterable by entity and date range.";
        });
    }

    public override async Task HandleAsync(GetAdminAuditRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await service.GetAdminAuditAsync(c.ClientId, c.SiteId, r.Entity, r.Page, r.PageSize, r.From, r.To, ct);
        await Send.OkAsync(result, ct);
    }
}

