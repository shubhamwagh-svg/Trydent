using CFS.Alerts.Application.Abstractions;
using CFS.Alerts.Application.Common;
using CFS.Alerts.Application.Reports;
using FastEndpoints;

namespace CFS.Alerts.Api.Endpoints.Reports;

public sealed class ListSchedulesRequest
{
    public string? Q { get; set; }
    public string? Status { get; set; } = "all";
    public string? Kind { get; set; } = "all";
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 10;
}

public sealed class ListSchedulesEndpoint(IReportManagementService service, IRequestContextAccessor ctx)
    : Endpoint<ListSchedulesRequest, PagedResult<ReportScheduleDto>>
{
    public override void Configure()
    {
        Get("api/reports/schedules");
        Policies("site-reports.view|site-reports.manage");
        Tags("Reports");
        Summary(s => s.Summary = "List scheduled reports with search and status/kind filters");
    }

    public override async Task HandleAsync(ListSchedulesRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var res = await service.ListSchedulesAsync(c, r.Q, r.Status, r.Kind, r.Page, r.PageSize, ct);
        await Send.OkAsync(res, ct);
    }
}

public sealed class ScheduleIdRequest
{
    public string Id { get; set; } = string.Empty;
}

public sealed class GetScheduleEndpoint(IReportManagementService service, IRequestContextAccessor ctx)
    : Endpoint<ScheduleIdRequest, ReportScheduleDto>
{
    public override void Configure()
    {
        Get("api/reports/schedules/{id}");
        Policies("site-reports.view|site-reports.manage");
        Tags("Reports");
        Summary(s => s.Summary = "Get one scheduled report");
    }

    public override async Task HandleAsync(ScheduleIdRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var res = await service.GetScheduleAsync(c, r.Id, ct);
        await Send.OkAsync(res, ct);
    }
}

public sealed class SaveScheduleRequest
{
    public string? Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Kind { get; set; } = "Inbuilt";
    public string Report { get; set; } = string.Empty;
    public string Frequency { get; set; } = "Daily";
    public string Time { get; set; } = "08:00";
    public int Day { get; set; } = 1;
    public string? Timezone { get; set; } = ReportScheduleCalculator.DefaultTimezone;
    public string Format { get; set; } = "CSV";
    public List<string> Recipients { get; set; } = [];
}

public sealed class CreateScheduleEndpoint(IReportManagementService service, IRequestContextAccessor ctx)
    : Endpoint<SaveScheduleRequest, ReportScheduleDto>
{
    public override void Configure()
    {
        Post("api/reports/schedules");
        Policies("site-reports.manage");
        Tags("Reports");
        Summary(s => s.Summary = "Create a recurring report schedule");
    }

    public override async Task HandleAsync(SaveScheduleRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var res = await service.CreateScheduleAsync(
            c,
            new UpsertScheduleRequest(r.Name, r.Kind, r.Report, r.Frequency, r.Time, r.Day, r.Timezone, r.Format, r.Recipients),
            ct);
        await Send.CreatedAtAsync<GetScheduleEndpoint>(new { id = res.Id }, res, cancellation: ct);
    }
}

public sealed class UpdateScheduleEndpoint(IReportManagementService service, IRequestContextAccessor ctx)
    : Endpoint<SaveScheduleRequest, ReportScheduleDto>
{
    public override void Configure()
    {
        Put("api/reports/schedules/{id}");
        Policies("site-reports.manage");
        Tags("Reports");
        Summary(s => s.Summary = "Edit a scheduled report");
    }

    public override async Task HandleAsync(SaveScheduleRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var id = r.Id ?? Route<string>("id") ?? string.Empty;
        var res = await service.UpdateScheduleAsync(
            c,
            id,
            new UpsertScheduleRequest(r.Name, r.Kind, r.Report, r.Frequency, r.Time, r.Day, r.Timezone, r.Format, r.Recipients),
            ct);
        await Send.OkAsync(res, ct);
    }
}

public sealed class SetScheduleStatusRequest
{
    public string Id { get; set; } = string.Empty;
    public bool Active { get; set; }
}

public sealed class SetScheduleStatusEndpoint(IReportManagementService service, IRequestContextAccessor ctx)
    : Endpoint<SetScheduleStatusRequest, ReportScheduleDto>
{
    public override void Configure()
    {
        Patch("api/reports/schedules/{id}/status");
        Policies("site-reports.manage");
        Tags("Reports");
        Summary(s => s.Summary = "Pause or resume a scheduled report");
    }

    public override async Task HandleAsync(SetScheduleStatusRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var res = await service.SetScheduleStatusAsync(c, r.Id, r.Active, ct);
        await Send.OkAsync(res, ct);
    }
}

public sealed class DeleteScheduleEndpoint(IReportManagementService service, IRequestContextAccessor ctx)
    : Endpoint<ScheduleIdRequest>
{
    public override void Configure()
    {
        Delete("api/reports/schedules/{id}");
        Policies("site-reports.manage");
        Tags("Reports");
        Summary(s => s.Summary = "Delete a scheduled report");
    }

    public override async Task HandleAsync(ScheduleIdRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        await service.DeleteScheduleAsync(c, r.Id, ct);
        await Send.NoContentAsync(ct);
    }
}

public sealed class RunScheduleNowEndpoint(IReportManagementService service, IRequestContextAccessor ctx)
    : Endpoint<ScheduleIdRequest, RunNowAcceptedDto>
{
    public override void Configure()
    {
        Post("api/reports/schedules/{id}/run-now");
        Policies("site-reports.manage");
        Tags("Reports");
        Summary(s => s.Summary = "Trigger immediate report generation and email delivery");
    }

    public override async Task HandleAsync(ScheduleIdRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var res = await service.TriggerRunNowAsync(c, r.Id, ct);
        await Send.ResponseAsync(res, StatusCodes.Status202Accepted, ct);
    }
}

public sealed class ListDeliveryLogsRequest
{
    public string? ScheduleId { get; set; }
    public string? Status { get; set; }
    public string? Trigger { get; set; }
    public string? Recipient { get; set; }
    public DateTimeOffset? From { get; set; }
    public DateTimeOffset? To { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 25;
}

public sealed class GetScheduleLogsEndpoint(IReportManagementService service, IRequestContextAccessor ctx)
    : Endpoint<ListDeliveryLogsRequest, PagedResult<ReportDeliveryLogDto>>
{
    public override void Configure()
    {
        Get("api/reports/schedules/{id}/logs");
        Policies("site-reports.view|site-reports.manage");
        Tags("Reports");
        Summary(s => s.Summary = "Get email delivery logs for one scheduled report");
    }

    public override async Task HandleAsync(ListDeliveryLogsRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var scheduleId = Route<string>("id");
        var res = await service.ListDeliveryLogsAsync(
            c, scheduleId, r.Status, r.Trigger, r.Recipient, r.From, r.To, r.Page, r.PageSize, ct);
        await Send.OkAsync(res, ct);
    }
}

public sealed class GetGlobalDeliveryLogsEndpoint(IReportManagementService service, IRequestContextAccessor ctx)
    : Endpoint<ListDeliveryLogsRequest, PagedResult<ReportDeliveryLogDto>>
{
    public override void Configure()
    {
        Get("api/reports/delivery-logs");
        Policies("site-reports.view|site-reports.manage");
        Tags("Reports");
        Summary(s => s.Summary = "Get global email delivery logs across all schedules");
    }

    public override async Task HandleAsync(ListDeliveryLogsRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var res = await service.ListDeliveryLogsAsync(
            c, r.ScheduleId, r.Status, r.Trigger, r.Recipient, r.From, r.To, r.Page, r.PageSize, ct);
        await Send.OkAsync(res, ct);
    }
}

public sealed class RetryDeliveryLogRequest
{
    public string LogId { get; set; } = string.Empty;
}

public sealed class RetryDeliveryLogEndpoint(IReportManagementService service, IRequestContextAccessor ctx)
    : Endpoint<RetryDeliveryLogRequest, RetryAcceptedDto>
{
    public override void Configure()
    {
        Post("api/reports/delivery-logs/{logId}/retry");
        Policies("site-reports.manage");
        Tags("Reports");
        Summary(s => s.Summary = "Retry failed or partial email delivery");
    }

    public override async Task HandleAsync(RetryDeliveryLogRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var res = await service.RetryDeliveryLogAsync(c, r.LogId, ct);
        await Send.ResponseAsync(res, StatusCodes.Status202Accepted, ct);
    }
}
