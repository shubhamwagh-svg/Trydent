using CFS.Alerts.Application.Abstractions;
using CFS.Alerts.Application.Common;
using CFS.Alerts.Application.Reports;
using FastEndpoints;

namespace CFS.Alerts.Api.Endpoints.Reports;

public sealed class ListCustomReportsRequest
{
    public string? Q { get; set; }
    public string? Source { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
}

public sealed class ListCustomReportsEndpoint(IReportManagementService service, IRequestContextAccessor ctx)
    : Endpoint<ListCustomReportsRequest, PagedResult<CustomReportDto>>
{
    public override void Configure()
    {
        Get("api/reports/custom");
        Policies("site-reports.view|site-reports.manage");
        Tags("Reports");
        Summary(s => s.Summary = "List saved custom reports for the current site and user");
    }

    public override async Task HandleAsync(ListCustomReportsRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var res = await service.ListCustomReportsAsync(c, r.Q, r.Source, r.Page, r.PageSize, ct);
        await Send.OkAsync(res, ct);
    }
}

public sealed class CustomReportIdRequest
{
    public string Id { get; set; } = string.Empty;
}

public sealed class GetCustomReportEndpoint(IReportManagementService service, IRequestContextAccessor ctx)
    : Endpoint<CustomReportIdRequest, CustomReportDto>
{
    public override void Configure()
    {
        Get("api/reports/custom/{id}");
        Policies("site-reports.view|site-reports.manage");
        Tags("Reports");
        Summary(s => s.Summary = "Get one saved custom report");
    }

    public override async Task HandleAsync(CustomReportIdRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var res = await service.GetCustomReportAsync(c, r.Id, ct);
        await Send.OkAsync(res, ct);
    }
}

public sealed class SaveCustomReportRequest
{
    public string? Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string Source { get; set; } = string.Empty;
    public List<string> Cols { get; set; } = [];
    public string? Period { get; set; } = "all";
    public DateTimeOffset? DateFrom { get; set; }
    public DateTimeOffset? DateTo { get; set; }
    public List<ReportRuleDto>? Rules { get; set; }
    public List<string>? GroupBys { get; set; }
    public string? Chart { get; set; } = "none";
    public string? SortBy { get; set; }
    public bool Asc { get; set; }
    public string? Format { get; set; } = "csv";
    public string? Schedule { get; set; }
    public List<string>? Recipients { get; set; }
}

public sealed class CreateCustomReportEndpoint(IReportManagementService service, IRequestContextAccessor ctx)
    : Endpoint<SaveCustomReportRequest, CustomReportDto>
{
    public override void Configure()
    {
        Post("api/reports/custom");
        Policies("site-reports.manage");
        Tags("Reports");
        Summary(s => s.Summary = "Create and save a custom report");
    }

    public override async Task HandleAsync(SaveCustomReportRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var res = await service.CreateCustomReportAsync(
            c,
            new UpsertCustomReportRequest(
                r.Name, r.Description, r.Source, r.Cols, r.Period, r.DateFrom, r.DateTo,
                r.Rules, r.GroupBys, r.Chart, r.SortBy, r.Asc, r.Format, r.Schedule, r.Recipients),
            ct);
        await Send.CreatedAtAsync<GetCustomReportEndpoint>(new { id = res.Id }, res, cancellation: ct);
    }
}

public sealed class UpdateCustomReportEndpoint(IReportManagementService service, IRequestContextAccessor ctx)
    : Endpoint<SaveCustomReportRequest, CustomReportDto>
{
    public override void Configure()
    {
        Put("api/reports/custom/{id}");
        Policies("site-reports.manage");
        Tags("Reports");
        Summary(s => s.Summary = "Update a saved custom report");
    }

    public override async Task HandleAsync(SaveCustomReportRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var id = r.Id ?? Route<string>("id") ?? string.Empty;
        var res = await service.UpdateCustomReportAsync(
            c,
            id,
            new UpsertCustomReportRequest(
                r.Name, r.Description, r.Source, r.Cols, r.Period, r.DateFrom, r.DateTo,
                r.Rules, r.GroupBys, r.Chart, r.SortBy, r.Asc, r.Format, r.Schedule, r.Recipients),
            ct);
        await Send.OkAsync(res, ct);
    }
}

public sealed class DeleteCustomReportEndpoint(IReportManagementService service, IRequestContextAccessor ctx)
    : Endpoint<CustomReportIdRequest>
{
    public override void Configure()
    {
        Delete("api/reports/custom/{id}");
        Policies("site-reports.manage");
        Tags("Reports");
        Summary(s => s.Summary = "Delete a saved custom report");
    }

    public override async Task HandleAsync(CustomReportIdRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        await service.DeleteCustomReportAsync(c, r.Id, ct);
        await Send.NoContentAsync(ct);
    }
}

public sealed class CustomReportQueryRequest
{
    public string Source { get; set; } = string.Empty;
    public List<string>? Cols { get; set; }
    public string? Period { get; set; } = "all";
    public DateTimeOffset? DateFrom { get; set; }
    public DateTimeOffset? DateTo { get; set; }
    public List<ReportRuleDto>? Rules { get; set; }
    public List<string>? GroupBys { get; set; }
    public string? SortBy { get; set; }
    public bool Asc { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 200;
    public string? Timezone { get; set; }
    public string? Format { get; set; }
    public string? FileName { get; set; }
}

public sealed class QueryCustomReportEndpoint(IReportQueryExecutor executor, IRequestContextAccessor ctx)
    : Endpoint<CustomReportQueryRequest, ReportQueryResultDto>
{
    public override void Configure()
    {
        Post("api/reports/custom/query");
        Policies("site-reports.view|site-reports.manage");
        Tags("Reports");
        Summary(s => s.Summary = "Server-side query, filter, group, sort, and paginate custom report data");
    }

    public override async Task HandleAsync(CustomReportQueryRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var spec = new ReportQuerySpec(
            r.Source,
            r.Cols ?? [],
            r.Period ?? "all",
            r.DateFrom,
            r.DateTo,
            r.Rules ?? [],
            r.GroupBys ?? [],
            r.SortBy,
            r.Asc,
            r.Page,
            r.PageSize,
            string.IsNullOrWhiteSpace(r.Timezone) ? ReportScheduleCalculator.DefaultTimezone : r.Timezone);

        var result = await executor.QueryAsync(c.ClientId, c.SiteId, spec, ct);
        await Send.OkAsync(result, ct);
    }
}

public sealed class ExportCustomReportEndpoint(
    IReportQueryExecutor executor,
    IReportFileGenerator fileGenerator,
    IRequestContextAccessor ctx,
    IConfiguration configuration)
    : Endpoint<CustomReportQueryRequest>
{
    public override void Configure()
    {
        Post("api/reports/custom/export");
        Policies("site-reports.view|site-reports.manage");
        Tags("Reports");
        Summary(s => s.Summary = "Export all matching report rows to CSV or Excel (.xlsx)");
    }

    public override async Task HandleAsync(CustomReportQueryRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var format = ReportValidation.NormalizeCustomFormat(r.Format);
        var timezone = string.IsNullOrWhiteSpace(r.Timezone) ? ReportScheduleCalculator.DefaultTimezone : r.Timezone.Trim();

        var maxRows = Math.Clamp(configuration.GetValue<int?>("Reports:MaxExportRows") ?? 100_000, 1000, 500_000);
        var spec = new ReportQuerySpec(
            r.Source,
            r.Cols ?? [],
            r.Period ?? "all",
            r.DateFrom,
            r.DateTo,
            r.Rules ?? [],
            r.GroupBys ?? [],
            r.SortBy,
            r.Asc,
            1,
            1,
            timezone);

        var sourceDef = ReportValidation.RequireAnyQueryableSource(r.Source);
        var cols = ReportValidation.ValidateAndNormalizeColumns(sourceDef, spec.Cols, requireAtLeastOne: false);
        var colMetas = cols.Select(k =>
        {
            var col = sourceDef.ColumnMap[k];
            return new ReportColumnMetaDto(col.Key, col.Label, col.Kind);
        }).ToList();

        var preview = spec.GroupBys.Count > 0
            ? await executor.QueryAsync(c.ClientId, c.SiteId, spec, ct)
            : null;
        var rows = await executor.QueryAllForExportAsync(c.ClientId, c.SiteId, spec, maxRows, ct);

        var baseName = string.IsNullOrWhiteSpace(r.FileName) ? sourceDef.SourceId : r.FileName;
        var file = fileGenerator.Generate(baseName, format, colMetas, rows, preview?.Groups, timezone);

        await Send.BytesAsync(file.Content, file.FileName, file.ContentType, cancellation: ct);
    }
}
