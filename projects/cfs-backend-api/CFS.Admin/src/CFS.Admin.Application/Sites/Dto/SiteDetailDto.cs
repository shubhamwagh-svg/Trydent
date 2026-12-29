namespace CFS.Admin.Application.Sites;

public sealed record SiteLocationDto(
    Guid Id,
    Guid SiteId,
    string Name,
    string Code,
    string Type,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt);

public sealed record SiteDrawerCountsDto(
    int Areas,
    int YardBlocks,
    int Gates,
    int Equipment);

public sealed record SiteAssignedUserDto(
    Guid UserId,
    string UserName,
    string FullName,
    string? Email,
    string Role);

public sealed record SiteDetailDto(
    Guid Id,
    Guid ClientId,
    string ClientName,
    string Name,
    string Code,
    string? Type,
    string? Address,
    string? City,
    string? State,
    string? Region,
    string? Country,
    double? Latitude,
    double? Longitude,
    string? ContactEmail,
    string? ContactPhone,
    string Status,
    string? TimeZone,
    string? OperatingHours,
    string? DateFormat,
    int? DefaultContainerCapacity,
    bool GateOperationEnabled,
    bool NotificationsEnabled,
    bool IsActive,
    int LocationsCount,
    int AssignedUsersCount,
    SiteDrawerCountsDto DrawerCounts,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt,
    IReadOnlyList<SiteLocationDto> Locations,
    string AutoTask = "off",
    string? AutoTaskUpdatedBy = null,
    DateTimeOffset? AutoTaskUpdatedTime = null);

public sealed record SiteSummaryCountItemDto(int Count, int ChangeInRange);

public sealed record SiteSummaryCountsDto(
    SiteSummaryCountItemDto TotalSites,
    SiteSummaryCountItemDto ActiveSites,
    SiteSummaryCountItemDto InactiveSites,
    SiteSummaryCountItemDto TotalLocations);

public sealed record SiteQueryFilter(
    int Page = 1,
    int PageSize = 10,
    string? Sort = null,
    string? Search = null,
    string? Status = null,
    string? Region = null,
    string? Country = null,
    Guid? ClientId = null,
    DateTimeOffset? From = null,
    DateTimeOffset? To = null);
