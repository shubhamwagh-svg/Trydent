using CFS.Gate.Application.Abstractions.Persistence;
using CFS.Gate.Application.Abstractions.Security;
using CFS.Gate.Application.Common.Exceptions;
using CFS.Gate.Application.Common.Models;
using CFS.Gate.Application.Common.Security;
using CFS.Gate.Application.Common.Utils;
using CFS.Gate.Application.Inventory.Models;
using MediatR;

namespace CFS.Gate.Application.Inventory.Queries;

public sealed class GetInventoryContainersHandler(
    IInventoryRepository repo,
    IRequestContextAccessor ctx)
    : IRequestHandler<GetInventoryContainersQuery, PagedResult<InventoryContainerDto>>
{
    public Task<PagedResult<InventoryContainerDto>> Handle(GetInventoryContainersQuery request, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext(GatePermissions.InventoryRead);
        return repo.SearchContainersAsync(c.ClientId, c.SiteId, c.UserId, request.Criteria, ct);
    }
}

public sealed class GetInventorySummaryHandler(
    IInventoryRepository repo,
    IRequestContextAccessor ctx)
    : IRequestHandler<GetInventorySummaryQuery, InventorySummaryDto>
{
    public Task<InventorySummaryDto> Handle(GetInventorySummaryQuery request, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext(GatePermissions.InventoryRead);
        return repo.GetSummaryAsync(c.ClientId, c.SiteId, request.From, request.To, ct);
    }
}

public sealed class GetYardSummaryHandler(
    IInventoryRepository repo,
    IRequestContextAccessor ctx)
    : IRequestHandler<GetYardSummaryQuery, YardSummaryDto>
{
    public Task<YardSummaryDto> Handle(GetYardSummaryQuery request, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext(GatePermissions.InventoryRead);
        _ = TimeZoneResolver.Resolve(request.Tz);
        return repo.GetYardSummaryAsync(c.ClientId, c.SiteId, request.At, request.Tz, ct);
    }
}

public sealed class GetInventoryByLineSummaryHandler(
    IInventoryRepository repo,
    IRequestContextAccessor ctx)
    : IRequestHandler<GetInventoryByLineSummaryQuery, InventoryByLineSummaryDto>
{
    public Task<InventoryByLineSummaryDto> Handle(GetInventoryByLineSummaryQuery request, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext(GatePermissions.InventoryRead);
        var top = request.Top > 0 ? request.Top : 8;
        return repo.GetSummaryByLineAsync(
            c.ClientId,
            c.SiteId,
            request.Location,
            top,
            request.CargoType,
            request.Hazardous,
            request.From,
            request.To,
            ct);
    }
}

public sealed class GetInventoryTypeCargoCountsHandler(
    IInventoryRepository repo,
    IRequestContextAccessor ctx)
    : IRequestHandler<GetInventoryTypeCargoCountsQuery, InventoryTypeCargoCountsResponse>
{
    public Task<InventoryTypeCargoCountsResponse> Handle(GetInventoryTypeCargoCountsQuery request, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext(GatePermissions.InventoryRead);
        return repo.GetTypeCargoCountsAsync(c.ClientId, c.SiteId, request.From, request.To, request.InYardOnly, ct);
    }
}

public sealed class GetInventoryLookupsHandler(
    IInventoryRepository repo,
    IRequestContextAccessor ctx)
    : IRequestHandler<GetInventoryLookupsQuery, InventoryLookupsDto>
{
    public Task<InventoryLookupsDto> Handle(GetInventoryLookupsQuery request, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext(GatePermissions.InventoryRead);
        return repo.GetLookupsAsync(c.ClientId, c.SiteId, ct);
    }
}

public sealed class GetInventoryContainerDetailHandler(
    IInventoryRepository repo,
    IRequestContextAccessor ctx)
    : IRequestHandler<GetInventoryContainerDetailQuery, InventoryContainerDetailDto>
{
    public async Task<InventoryContainerDetailDto> Handle(GetInventoryContainerDetailQuery request, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext(GatePermissions.InventoryRead);
        var detail = await repo.GetContainerDetailAsync(c.ClientId, c.SiteId, request.ContainerNo, c.UserId, ct);
        if (detail is null)
            throw new NotFoundException($"Container '{request.ContainerNo}' was not found.");
        return detail;
    }
}

public sealed class GetContainerMovementsHandler(
    IInventoryRepository repo,
    IRequestContextAccessor ctx)
    : IRequestHandler<GetContainerMovementsQuery, IReadOnlyList<ContainerMovementStageDto>>
{
    public Task<IReadOnlyList<ContainerMovementStageDto>> Handle(GetContainerMovementsQuery request, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext(GatePermissions.InventoryRead);
        return repo.GetMovementsAsync(c.ClientId, c.SiteId, request.ContainerNo, ct);
    }
}

public sealed class GetDwellSummaryHandler(
    IInventoryRepository repo,
    IRequestContextAccessor ctx)
    : IRequestHandler<GetDwellSummaryQuery, DwellSummaryDto>
{
    public Task<DwellSummaryDto> Handle(GetDwellSummaryQuery request, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext(GatePermissions.InventoryRead);
        var compareDays = request.CompareDays ?? 7;
        return repo.GetDwellSummaryAsync(
            c.ClientId,
            c.SiteId,
            request.At,
            compareDays,
            request.TierDays,
            request.From,
            request.To,
            ct);
    }
}

public sealed class GetDwellAgingHandler(
    IInventoryRepository repo,
    IRequestContextAccessor ctx)
    : IRequestHandler<GetDwellAgingQuery, IReadOnlyList<DwellAgingItemDto>>
{
    public Task<IReadOnlyList<DwellAgingItemDto>> Handle(GetDwellAgingQuery request, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext(GatePermissions.InventoryRead);
        var minDays = request.MinDays ?? 15;
        var limit = request.Limit ?? 5;
        return repo.GetDwellAgingAsync(c.ClientId, c.SiteId, minDays, limit, ct);
    }
}

public sealed class GetDwellHeatmapHandler(
    IInventoryRepository repo,
    IRequestContextAccessor ctx)
    : IRequestHandler<GetDwellHeatmapQuery, IReadOnlyList<DwellHeatmapItemDto>>
{
    public Task<IReadOnlyList<DwellHeatmapItemDto>> Handle(GetDwellHeatmapQuery request, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext(GatePermissions.InventoryRead);
        return repo.GetDwellHeatmapAsync(c.ClientId, c.SiteId, ct);
    }
}

public sealed class GetContainerHoldsHandler(
    IInventoryRepository repo,
    IRequestContextAccessor ctx)
    : IRequestHandler<GetContainerHoldsQuery, IReadOnlyList<ContainerHoldDto>>
{
    public Task<IReadOnlyList<ContainerHoldDto>> Handle(GetContainerHoldsQuery request, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext(GatePermissions.InventoryRead);
        return repo.GetHoldsAsync(c.ClientId, c.SiteId, request.ContainerNo, ct);
    }
}

public sealed class GetInventoryHoldsHandler(
    IInventoryRepository repo,
    IRequestContextAccessor ctx)
    : IRequestHandler<GetInventoryHoldsQuery, PagedResult<ContainerHoldDto>>
{
    public Task<PagedResult<ContainerHoldDto>> Handle(GetInventoryHoldsQuery request, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext(GatePermissions.InventoryRead);
        return repo.SearchHoldsAsync(c.ClientId, c.SiteId, request.Criteria, ct);
    }
}

public sealed class GetInventoryHoldsSummaryHandler(
    IInventoryRepository repo,
    IRequestContextAccessor ctx)
    : IRequestHandler<GetInventoryHoldsSummaryQuery, HoldsSummaryDto>
{
    public Task<HoldsSummaryDto> Handle(GetInventoryHoldsSummaryQuery request, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext(GatePermissions.InventoryRead);
        return repo.GetHoldsSummaryAsync(c.ClientId, c.SiteId, request.Tz, ct);
    }
}

public sealed class GetContainerDocumentsHandler(
    IInventoryRepository repo,
    IRequestContextAccessor ctx)
    : IRequestHandler<GetContainerDocumentsQuery, IReadOnlyList<ContainerDocumentDto>>
{
    public Task<IReadOnlyList<ContainerDocumentDto>> Handle(GetContainerDocumentsQuery request, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext(GatePermissions.InventoryRead);
        return repo.GetDocumentsAsync(c.ClientId, c.SiteId, request.ContainerNo, ct);
    }
}

public sealed class GetContainerDocumentFileHandler(
    IInventoryRepository repo,
    IRequestContextAccessor ctx)
    : IRequestHandler<GetContainerDocumentFileQuery, DocumentFileResultDto>
{
    public async Task<DocumentFileResultDto> Handle(GetContainerDocumentFileQuery request, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext(GatePermissions.InventoryRead);
        var doc = await repo.GetDocumentFileAsync(c.ClientId, c.SiteId, request.DocumentId, ct);
        if (doc is null)
            throw new NotFoundException($"Document '{request.DocumentId}' was not found.");
        return doc;
    }
}

public sealed class GetContainerCustomsHandler(
    IInventoryRepository repo,
    IRequestContextAccessor ctx)
    : IRequestHandler<GetContainerCustomsQuery, ContainerCustomsDto>
{
    public Task<ContainerCustomsDto> Handle(GetContainerCustomsQuery request, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext(GatePermissions.InventoryRead);
        return repo.GetCustomsAsync(c.ClientId, c.SiteId, request.ContainerNo, ct);
    }
}

public sealed class GetContainerPhotosHandler(
    IInventoryRepository repo,
    IRequestContextAccessor ctx)
    : IRequestHandler<GetContainerPhotosQuery, IReadOnlyList<ContainerPhotoDto>>
{
    public Task<IReadOnlyList<ContainerPhotoDto>> Handle(GetContainerPhotosQuery request, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext(GatePermissions.InventoryRead);
        return repo.GetPhotosAsync(c.ClientId, c.SiteId, request.ContainerNo, ct);
    }
}

public sealed class GetContainerAlertsHandler(
    IInventoryRepository repo,
    IRequestContextAccessor ctx)
    : IRequestHandler<GetContainerAlertsQuery, IReadOnlyList<ContainerAlertDto>>
{
    public Task<IReadOnlyList<ContainerAlertDto>> Handle(GetContainerAlertsQuery request, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext(GatePermissions.InventoryRead);
        return repo.GetAlertsAsync(c.ClientId, c.SiteId, request.ContainerNo, ct);
    }
}

public sealed class GetContainerAuditHandler(
    IInventoryRepository repo,
    IRequestContextAccessor ctx)
    : IRequestHandler<GetContainerAuditQuery, IReadOnlyList<ContainerAuditDto>>
{
    public Task<IReadOnlyList<ContainerAuditDto>> Handle(GetContainerAuditQuery request, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext(GatePermissions.InventoryRead);
        return repo.GetAuditAsync(c.ClientId, c.SiteId, request.ContainerNo, ct);
    }
}

public sealed class GetSavedFiltersHandler(
    IInventoryRepository repo,
    IRequestContextAccessor ctx)
    : IRequestHandler<GetSavedFiltersQuery, IReadOnlyList<SavedFilterDto>>
{
    public Task<IReadOnlyList<SavedFilterDto>> Handle(GetSavedFiltersQuery request, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext(GatePermissions.InventoryRead);
        return repo.GetSavedFiltersAsync(c.ClientId, c.SiteId, c.UserId, ct);
    }
}

public sealed class ExportInventoryContainersHandler(
    IInventoryRepository repo,
    IRequestContextAccessor ctx)
    : IRequestHandler<ExportInventoryContainersQuery, byte[]>
{
    public Task<byte[]> Handle(ExportInventoryContainersQuery request, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext(GatePermissions.InventoryRead);
        return repo.ExportContainersCsvAsync(c.ClientId, c.SiteId, request.Criteria, ct);
    }
}

public sealed class GetInventoryContainerEventsHandler(
    IInventoryRepository repo,
    IRequestContextAccessor ctx)
    : IRequestHandler<GetInventoryContainerEventsQuery, PagedResult<InventoryContainerEventDto>>
{
    public Task<PagedResult<InventoryContainerEventDto>> Handle(GetInventoryContainerEventsQuery request, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext(GatePermissions.InventoryRead);
        return repo.SearchContainerEventsAsync(
            c.ClientId,
            c.SiteId,
            c.UserId,
            request.From,
            request.To,
            request.Criteria,
            ct);
    }
}

public sealed class GetContainerHistoryReportHandler(
    IInventoryRepository repo,
    IRequestContextAccessor ctx)
    : IRequestHandler<GetContainerHistoryReportQuery, PagedResult<ContainerHistoryReportItemDto>>
{
    public Task<PagedResult<ContainerHistoryReportItemDto>> Handle(GetContainerHistoryReportQuery request, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext(GatePermissions.InventoryRead);
        var page = Math.Max(1, request.Page);
        var pageSize = Math.Clamp(request.PageSize, 1, 100);
        return repo.GetContainerHistoryReportAsync(
            c.ClientId,
            c.SiteId,
            request.From,
            request.To,
            request.Q,
            request.Status,
            page,
            pageSize,
            ct);
    }
}

