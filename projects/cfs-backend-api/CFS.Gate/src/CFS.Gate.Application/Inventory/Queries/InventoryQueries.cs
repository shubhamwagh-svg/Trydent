using CFS.Gate.Application.Common.Models;
using CFS.Gate.Application.Inventory.Models;
using MediatR;

namespace CFS.Gate.Application.Inventory.Queries;

public sealed record GetInventoryContainersQuery(
    InventorySearchCriteria Criteria) : IRequest<PagedResult<InventoryContainerDto>>;

public sealed record GetInventorySummaryQuery(
    DateTimeOffset? From,
    DateTimeOffset? To) : IRequest<InventorySummaryDto>;

public sealed record GetYardSummaryQuery(
    DateTimeOffset? At = null,
    string? Tz = null) : IRequest<YardSummaryDto>;

public sealed record GetInventoryByLineSummaryQuery(
    string? Location = null,
    int Top = 8,
    string? CargoType = null,
    string? Hazardous = null,
    DateTimeOffset? From = null,
    DateTimeOffset? To = null) : IRequest<InventoryByLineSummaryDto>;

public sealed record GetInventoryTypeCargoCountsQuery(
    DateTimeOffset? From = null,
    DateTimeOffset? To = null,
    bool? InYardOnly = null) : IRequest<InventoryTypeCargoCountsResponse>;

public sealed record GetInventoryLookupsQuery() : IRequest<InventoryLookupsDto>;

public sealed record GetInventoryContainerDetailQuery(
    string ContainerNo) : IRequest<InventoryContainerDetailDto>;

public sealed record GetContainerMovementsQuery(
    string ContainerNo) : IRequest<IReadOnlyList<ContainerMovementStageDto>>;

public sealed record GetDwellSummaryQuery(
    DateTimeOffset? At,
    int? CompareDays,
    IReadOnlyList<int>? TierDays = null,
    DateTimeOffset? From = null,
    DateTimeOffset? To = null) : IRequest<DwellSummaryDto>;

public sealed record GetDwellAgingQuery(
    int? MinDays,
    int? Limit) : IRequest<IReadOnlyList<DwellAgingItemDto>>;

public sealed record GetDwellHeatmapQuery() : IRequest<IReadOnlyList<DwellHeatmapItemDto>>;

public sealed record GetContainerHoldsQuery(
    string ContainerNo) : IRequest<IReadOnlyList<ContainerHoldDto>>;

public sealed record GetInventoryHoldsQuery(
    HoldsSearchCriteria Criteria) : IRequest<PagedResult<ContainerHoldDto>>;

public sealed record GetInventoryHoldsSummaryQuery(
    string? Tz = null) : IRequest<HoldsSummaryDto>;

public sealed record GetContainerDocumentsQuery(
    string ContainerNo) : IRequest<IReadOnlyList<ContainerDocumentDto>>;

public sealed record GetContainerDocumentFileQuery(
    Guid DocumentId) : IRequest<DocumentFileResultDto>;

public sealed record GetContainerCustomsQuery(
    string ContainerNo) : IRequest<ContainerCustomsDto>;

public sealed record GetContainerPhotosQuery(
    string ContainerNo) : IRequest<IReadOnlyList<ContainerPhotoDto>>;

public sealed record GetContainerAlertsQuery(
    string ContainerNo) : IRequest<IReadOnlyList<ContainerAlertDto>>;

public sealed record GetContainerAuditQuery(
    string ContainerNo) : IRequest<IReadOnlyList<ContainerAuditDto>>;

public sealed record GetSavedFiltersQuery() : IRequest<IReadOnlyList<SavedFilterDto>>;

public sealed record ExportInventoryContainersQuery(
    InventorySearchCriteria Criteria) : IRequest<byte[]>;

public sealed record GetInventoryContainerEventsQuery(
    DateTimeOffset? From,
    DateTimeOffset? To,
    InventorySearchCriteria Criteria) : IRequest<PagedResult<InventoryContainerEventDto>>;

public sealed record GetContainerHistoryReportQuery(
    DateTimeOffset? From = null,
    DateTimeOffset? To = null,
    string? Q = null,
    string? Status = null,
    int Page = 1,
    int PageSize = 25) : IRequest<PagedResult<ContainerHistoryReportItemDto>>;

