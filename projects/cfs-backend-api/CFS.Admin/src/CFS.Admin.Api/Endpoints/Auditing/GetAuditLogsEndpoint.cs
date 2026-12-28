using CFS.Admin.Application.Auditing;
using FastEndpoints;
using MediatR;

namespace CFS.Admin.Api.Endpoints.Auditing;

public sealed class GetAuditLogsRequest
{
    public string? Category { get; set; }
    public DateTimeOffset? From { get; set; }
    public DateTimeOffset? To { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 25;
    public string? Q { get; set; }
}

public sealed class GetAuditLogsEndpoint(ISender sender) : Endpoint<GetAuditLogsRequest, AuditLogPagedResponse>
{
    public override void Configure()
    {
        Get("/api/audit-logs");
        Roles(EndpointAccess.Users);
        Description(x => x.WithTags(ApiTags.Auditing));
        Summary(s =>
        {
            s.Summary = "Get Admin audit logs for login activity and user/role changes";
            s.Description = "Supports category=login or category=users-roles with date range, search (q), site scope, and pagination.";
        });
    }

    public override async Task HandleAsync(GetAuditLogsRequest req, CancellationToken ct)
    {
        Guid? headerClientId = Guid.TryParse(HttpContext.Request.Headers["X-Client-Id"].FirstOrDefault(), out var cid) && cid != Guid.Empty ? cid : null;
        Guid? headerSiteId = Guid.TryParse(HttpContext.Request.Headers["X-Site-Id"].FirstOrDefault(), out var sid) && sid != Guid.Empty ? sid : null;

        await HttpContext.ExecuteResultAsync(await sender.Send(
            new GetAuditLogsQuery(
                req.Category,
                req.From,
                req.To,
                req.Page,
                req.PageSize,
                req.Q,
                headerClientId,
                headerSiteId),
            ct));
    }
}
