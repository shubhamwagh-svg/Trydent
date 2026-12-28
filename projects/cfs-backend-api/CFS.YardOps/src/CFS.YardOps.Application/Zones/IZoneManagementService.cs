namespace CFS.YardOps.Application.Zones;

public interface IZoneManagementService
{
    Task<IReadOnlyList<ZoneCategoryDto>> ListCategoriesAsync(
        Guid clientId,
        Guid siteId,
        string? status,
        string? search,
        CancellationToken ct = default);

    Task<ZoneCategoryDto> CreateCategoryAsync(
        Guid clientId,
        Guid siteId,
        SaveZoneCategoryRequest request,
        string performedBy,
        CancellationToken ct = default);

    Task<ZoneCategoryDto> UpdateCategoryAsync(
        Guid clientId,
        Guid siteId,
        Guid id,
        SaveZoneCategoryRequest request,
        string performedBy,
        CancellationToken ct = default);

    Task DeleteCategoryAsync(
        Guid clientId,
        Guid siteId,
        Guid id,
        CancellationToken ct = default);

    Task<IReadOnlyList<ZoneDto>> ListZonesAsync(
        Guid clientId,
        Guid siteId,
        Guid? categoryId,
        string? block,
        string? status,
        string? search,
        CancellationToken ct = default);

    Task<ZoneDto> CreateZoneAsync(
        Guid clientId,
        Guid siteId,
        SaveZoneRequest request,
        string performedBy,
        CancellationToken ct = default);

    Task<ZoneDto> UpdateZoneAsync(
        Guid clientId,
        Guid siteId,
        Guid id,
        SaveZoneRequest request,
        string performedBy,
        CancellationToken ct = default);

    Task DeleteZoneAsync(
        Guid clientId,
        Guid siteId,
        Guid id,
        CancellationToken ct = default);
}
