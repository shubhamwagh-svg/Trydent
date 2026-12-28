using CFS.Admin.Api;
using CFS.Admin.Application.Dashboard;
using FastEndpoints;
using MediatR;

namespace CFS.Admin.Api.Endpoints.Dashboard;

public sealed class DashboardSummaryRequest
{
    public DateTimeOffset? From { get; set; }
    public DateTimeOffset? To { get; set; }
}

public sealed class GetDashboardSummaryEndpoint(ISender sender) : Endpoint<DashboardSummaryRequest>
{
    public override void Configure()
    {
        Get("/api/dashboard/summary");
        Policies("sa.dashboard.view|site-reports.view");
        Description(x => x.WithTags(ApiTags.Dashboard));
        Summary(s =>
        {
            s.Summary = "Get dashboard summary metrics";
            s.Description = "Returns overall KPI counts and summary statistics for clients, sites, and users, optionally filtered by date range.";
        });
    }

    public override async Task HandleAsync(DashboardSummaryRequest req, CancellationToken ct)
        => await HttpContext.ExecuteResultAsync(await sender.Send(new GetDashboardSummaryQuery(req.From, req.To), ct));
}

public sealed class TenantGrowthRequest
{
    public int Months { get; set; } = 6;
}

public sealed class GetTenantGrowthEndpoint(ISender sender) : Endpoint<TenantGrowthRequest>
{
    public override void Configure()
    {
        Get("/api/dashboard/client-growth");
        Policies("sa.dashboard.view|site-reports.view");
        Description(x => x.WithTags(ApiTags.Dashboard));
        Summary(s =>
        {
            s.Summary = "Get client growth trend";
            s.Description = "Returns monthly client onboarding growth metrics over the specified number of months.";
        });
    }

    public override async Task HandleAsync(TenantGrowthRequest req, CancellationToken ct)
        => await HttpContext.ExecuteResultAsync(await sender.Send(new GetTenantGrowthQuery(req.Months), ct));
}

public sealed class ActiveUsersTrendRequest
{
    public int Months { get; set; } = 6;
}

public sealed class GetActiveUsersTrendEndpoint(ISender sender) : Endpoint<ActiveUsersTrendRequest>
{
    public override void Configure()
    {
        Get("/api/dashboard/active-users-trend");
        Policies("sa.dashboard.view|site-reports.view");
        Description(x => x.WithTags(ApiTags.Dashboard));
        Summary(s =>
        {
            s.Summary = "Get active users trend";
            s.Description = "Returns monthly active user trend counts over the specified number of months.";
        });
    }

    public override async Task HandleAsync(ActiveUsersTrendRequest req, CancellationToken ct)
        => await HttpContext.ExecuteResultAsync(await sender.Send(new GetActiveUsersTrendQuery(req.Months), ct));
}

public sealed class GetSitesByStatusEndpoint(ISender sender) : EndpointWithoutRequest
{
    public override void Configure()
    {
        Get("/api/dashboard/sites-by-status");
        Policies("sa.dashboard.view|site-reports.view");
        Description(x => x.WithTags(ApiTags.Dashboard));
        Summary(s =>
        {
            s.Summary = "Get site breakdown by status";
            s.Description = "Returns the distribution count of sites grouped by operational status.";
        });
    }

    public override async Task HandleAsync(CancellationToken ct)
        => await HttpContext.ExecuteResultAsync(await sender.Send(new GetSitesByStatusQuery(), ct));
}

public sealed class RecentActivityRequest
{
    public int Limit { get; set; } = 10;
}

public sealed class GetRecentActivityEndpoint(ISender sender) : Endpoint<RecentActivityRequest>
{
    public override void Configure()
    {
        Get("/api/dashboard/recent-activity");
        Policies("sa.dashboard.view|site-reports.view");
        Description(x => x.WithTags(ApiTags.Dashboard));
        Summary(s =>
        {
            s.Summary = "Get recent administrative activity";
            s.Description = "Returns the most recent audit activity entries up to the requested limit.";
        });
    }

    public override async Task HandleAsync(RecentActivityRequest req, CancellationToken ct)
        => await HttpContext.ExecuteResultAsync(await sender.Send(new GetRecentActivityQuery(req.Limit), ct));
}

public sealed class GetNotificationsEndpoint(ISender sender) : EndpointWithoutRequest
{
    public override void Configure()
    {
        Get("/api/notifications");
        Policies("sa.notifications.view|sa.dashboard.view|site-reports.view");
        Description(x => x.WithTags(ApiTags.Dashboard));
        Summary(s =>
        {
            s.Summary = "Get notifications";
            s.Description = "Returns administrative notifications and unread counts for the authenticated user.";
        });
    }

    public override async Task HandleAsync(CancellationToken ct)
        => await HttpContext.ExecuteResultAsync(await sender.Send(new GetNotificationsQuery(), ct));
}

public sealed class MarkNotificationReadRequest
{
    public Guid Id { get; set; }
}

public sealed class MarkNotificationReadEndpoint(ISender sender) : Endpoint<MarkNotificationReadRequest>
{
    public override void Configure()
    {
        Post("/api/notifications/{id:guid}/read");
        Policies("sa.notifications.view|sa.dashboard.view|site-reports.view");
        Description(x => x.WithTags(ApiTags.Dashboard));
        Summary(s =>
        {
            s.Summary = "Mark a notification as read";
            s.Description = "Marks the specified notification as read for the authenticated user.";
        });
    }

    public override async Task HandleAsync(MarkNotificationReadRequest req, CancellationToken ct)
        => await HttpContext.ExecuteResultAsync(await sender.Send(new MarkNotificationReadCommand(req.Id), ct));
}

public sealed class MarkAllNotificationsReadEndpoint(ISender sender) : EndpointWithoutRequest
{
    public override void Configure()
    {
        Post("/api/notifications/read-all");
        Policies("sa.notifications.view|sa.dashboard.view|site-reports.view");
        Description(x => x.WithTags(ApiTags.Dashboard));
        Summary(s =>
        {
            s.Summary = "Mark all notifications as read";
            s.Description = "Marks all unread notifications as read for the authenticated user.";
        });
    }

    public override async Task HandleAsync(CancellationToken ct)
        => await HttpContext.ExecuteResultAsync(await sender.Send(new MarkAllNotificationsReadCommand(), ct));
}
