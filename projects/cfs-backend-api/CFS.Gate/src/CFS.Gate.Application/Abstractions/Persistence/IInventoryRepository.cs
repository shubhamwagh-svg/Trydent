using CFS.Gate.Application.Common.Models;
using CFS.Gate.Application.Inventory.Models;

namespace CFS.Gate.Application.Abstractions.Persistence;

public interface IInventoryRepository
{
    Task<PagedResult<InventoryContainerDto>> SearchContainersAsync(
        Guid clientId,
        Guid siteId,
        Guid currentUserId,
        InventorySearchCriteria criteria,
        CancellationToken ct);

    Task<InventoryContainerDetailDto?> GetContainerDetailAsync(
        Guid clientId,
        Guid siteId,
        string containerNo,
        Guid currentUserId,
        CancellationToken ct);

    Task<InventorySummaryDto> GetSummaryAsync(
        Guid clientId,
        Guid siteId,
        DateTimeOffset? from,
        DateTimeOffset? to,
        CancellationToken ct);

    Task<YardSummaryDto> GetYardSummaryAsync(
        Guid clientId,
        Guid siteId,
        DateTimeOffset? at,
        string? tz,
        CancellationToken ct) => Task.FromResult(new YardSummaryDto(
            "",
            0,
            new YardAvgDwellDto(0, "days"),
            new YardSummaryByCargoDto(0, 0, 0, new InventoryHazardousByCargoDto(0, 0, 0))));

    Task<InventoryByLineSummaryDto> GetSummaryByLineAsync(
        Guid clientId,
        Guid siteId,
        string? location,
        int top,
        string? cargoType,
        string? hazardous,
        DateTimeOffset? from,
        DateTimeOffset? to,
        CancellationToken ct);

    Task<InventoryTypeCargoCountsResponse> GetTypeCargoCountsAsync(
        Guid clientId,
        Guid siteId,
        DateTimeOffset? from,
        DateTimeOffset? to,
        bool? inYardOnly,
        CancellationToken ct);

    Task<InventoryLookupsDto> GetLookupsAsync(
        Guid clientId,
        Guid siteId,
        CancellationToken ct);

    Task<IReadOnlyList<ContainerMovementStageDto>> GetMovementsAsync(
        Guid clientId,
        Guid siteId,
        string containerNo,
        CancellationToken ct);

    Task<ContainerMoveResultDto> MoveContainerAsync(
        Guid clientId,
        Guid siteId,
        string containerNo,
        MoveContainerRequestDto request,
        string actorName,
        CancellationToken ct);

    Task<IReadOnlyList<ContainerHoldDto>> GetHoldsAsync(
        Guid clientId,
        Guid siteId,
        string containerNo,
        CancellationToken ct);

    Task<ContainerHoldDto> CreateHoldAsync(
        Guid clientId,
        Guid siteId,
        string containerNo,
        CreateHoldRequestDto request,
        string actorName,
        CancellationToken ct);

    Task<ContainerHoldDto> ReleaseHoldAsync(
        Guid clientId,
        Guid siteId,
        Guid holdId,
        string actorName,
        CancellationToken ct);

    Task<IReadOnlyList<ContainerDocumentDto>> GetDocumentsAsync(
        Guid clientId,
        Guid siteId,
        string containerNo,
        CancellationToken ct);

    Task<ContainerDocumentDto> UploadDocumentAsync(
        Guid clientId,
        Guid siteId,
        string containerNo,
        string type,
        string fileName,
        string contentType,
        long sizeBytes,
        byte[] fileBytes,
        string actorName,
        CancellationToken ct);

    Task<DocumentFileResultDto?> GetDocumentFileAsync(
        Guid clientId,
        Guid siteId,
        Guid documentId,
        CancellationToken ct);

    Task<bool> DeleteDocumentAsync(
        Guid clientId,
        Guid siteId,
        Guid documentId,
        string actorName,
        CancellationToken ct);

    Task<ContainerCustomsDto> GetCustomsAsync(
        Guid clientId,
        Guid siteId,
        string containerNo,
        CancellationToken ct);

    Task<ContainerCustomsDto> UpsertCustomsAsync(
        Guid clientId,
        Guid siteId,
        string containerNo,
        UpsertCustomsRequestDto request,
        string actorName,
        CancellationToken ct) =>
        throw new NotSupportedException("UpsertCustomsAsync is not supported by this repository.");

    Task<PagedResult<InventoryContainerEventDto>> SearchContainerEventsAsync(
        Guid clientId,
        Guid siteId,
        Guid currentUserId,
        DateTimeOffset? from,
        DateTimeOffset? to,
        InventorySearchCriteria criteria,
        CancellationToken ct) =>
        Task.FromResult(new PagedResult<InventoryContainerEventDto>([], criteria.Page, criteria.PageSize, 0));

    Task RefreshContainerCurrentAsync(
        Guid clientId,
        Guid siteId,
        IReadOnlyCollection<string>? containerNumbers,
        CancellationToken ct) =>
        Task.CompletedTask;

    Task<IReadOnlyList<ContainerPhotoDto>> GetPhotosAsync(
        Guid clientId,
        Guid siteId,
        string containerNo,
        CancellationToken ct);

    Task<IReadOnlyList<ContainerAlertDto>> GetAlertsAsync(
        Guid clientId,
        Guid siteId,
        string containerNo,
        CancellationToken ct);

    Task<IReadOnlyList<ContainerAuditDto>> GetAuditAsync(
        Guid clientId,
        Guid siteId,
        string containerNo,
        CancellationToken ct);

    Task<DwellSummaryDto> GetDwellSummaryAsync(
        Guid clientId,
        Guid siteId,
        DateTimeOffset? at,
        int compareDays,
        CancellationToken ct);

    Task<DwellSummaryDto> GetDwellSummaryAsync(
        Guid clientId,
        Guid siteId,
        DateTimeOffset? at,
        int compareDays,
        IReadOnlyList<int>? tierDays,
        DateTimeOffset? from,
        DateTimeOffset? to,
        CancellationToken ct) => GetDwellSummaryAsync(clientId, siteId, at ?? to, compareDays, ct);

    Task<IReadOnlyList<DwellAgingItemDto>> GetDwellAgingAsync(
        Guid clientId,
        Guid siteId,
        int minDays,
        int limit,
        CancellationToken ct);

    Task<IReadOnlyList<DwellHeatmapItemDto>> GetDwellHeatmapAsync(
        Guid clientId,
        Guid siteId,
        CancellationToken ct);

    Task<InventoryContainerDto> AddContainerAsync(
        Guid clientId,
        Guid siteId,
        AddContainerRequestDto request,
        string actorName,
        CancellationToken ct);

    Task<BulkAddContainersResponseDto> BulkAddContainersAsync(
        Guid clientId,
        Guid siteId,
        BulkAddContainersRequestDto request,
        string actorName,
        CancellationToken ct) => throw new NotSupportedException();

    Task<InventoryContainerDto> EditContainerAsync(
        Guid clientId,
        Guid siteId,
        string currentContainerNo,
        EditContainerRequestDto request,
        string actorName,
        CancellationToken ct) => throw new NotSupportedException();

    Task<bool> SetContainerStarAsync(
        Guid clientId,
        Guid siteId,
        Guid userId,
        string containerNo,
        bool starred,
        CancellationToken ct);

    Task<IReadOnlyList<SavedFilterDto>> GetSavedFiltersAsync(
        Guid clientId,
        Guid siteId,
        Guid userId,
        CancellationToken ct);

    Task<SavedFilterDto> CreateSavedFilterAsync(
        Guid clientId,
        Guid siteId,
        Guid userId,
        CreateSavedFilterRequestDto request,
        CancellationToken ct);

    Task<bool> DeleteSavedFilterAsync(
        Guid clientId,
        Guid siteId,
        Guid userId,
        Guid filterId,
        CancellationToken ct);

    Task<byte[]> ExportContainersCsvAsync(
        Guid clientId,
        Guid siteId,
        InventorySearchCriteria criteria,
        CancellationToken ct);

    Task<PagedResult<ContainerHoldDto>> SearchHoldsAsync(
        Guid clientId,
        Guid siteId,
        HoldsSearchCriteria criteria,
        CancellationToken ct) =>
        Task.FromResult(new PagedResult<ContainerHoldDto>([], criteria.Page, criteria.PageSize, 0));

    Task<HoldsSummaryDto> GetHoldsSummaryAsync(
        Guid clientId,
        Guid siteId,
        string? tz,
        CancellationToken ct) =>
        Task.FromResult(new HoldsSummaryDto(0, 0, 0, 0, []));

    Task<ContainerHoldDto> CreateHoldWithContextAsync(
        Guid clientId,
        Guid siteId,
        string containerNo,
        CreateHoldRequestDto request,
        string actorName,
        Guid actorUserId,
        bool strictValidation,
        CancellationToken ct) =>
        CreateHoldAsync(clientId, siteId, containerNo, request, actorName, ct);

    Task<ContainerHoldDto> ReleaseHoldAsync(
        Guid clientId,
        Guid siteId,
        string holdIdOrRef,
        ReleaseHoldRequestDto? request,
        string actorName,
        Guid actorUserId,
        CancellationToken ct) =>
        Guid.TryParse(holdIdOrRef, out var guid)
            ? ReleaseHoldAsync(clientId, siteId, guid, actorName, ct)
            : throw new NotSupportedException("Release by ref is not supported by this repository.");

    Task<(string Type, string Ref)?> GetFirstActiveHoldAsync(
        Guid clientId,
        Guid siteId,
        string containerNo,
        CancellationToken ct) =>
        Task.FromResult<(string Type, string Ref)?>(null);

    Task MarkContainersGatedOutAsync(
        Guid clientId,
        Guid siteId,
        IReadOnlyCollection<string> containerNumbers,
        DateTimeOffset gateOutAt,
        string sourceEventId,
        string actorName,
        CancellationToken ct) =>
        Task.CompletedTask;

    Task<PagedResult<ContainerHistoryReportItemDto>> GetContainerHistoryReportAsync(
        Guid clientId,
        Guid siteId,
        DateTimeOffset? from,
        DateTimeOffset? to,
        string? q,
        string? status,
        int page,
        int pageSize,
        CancellationToken ct) =>
        Task.FromResult(new PagedResult<ContainerHistoryReportItemDto>([], page, pageSize, 0));

    void InvalidateDwellCache(Guid clientId, Guid siteId) { }
}

