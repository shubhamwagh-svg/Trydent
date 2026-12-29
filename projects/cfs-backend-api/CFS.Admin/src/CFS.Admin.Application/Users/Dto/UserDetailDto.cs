namespace CFS.Admin.Application.Users;

public sealed record UserAssignedSiteDto(Guid SiteId, string SiteName, string Role);

public sealed record UserListItemDto(
    Guid Id,
    string UserName,
    string FullName,
    string FirstName,
    string LastName,
    string? Email,
    string? MobileNumber,
    string? Designation,
    string Status,
    bool IsActive,
    bool IsSystemAdmin,
    Guid? ClientId,
    string? ClientName,
    int? RoleId,
    string? RoleName,
    IReadOnlyList<UserAssignedSiteDto> AssignedSites,
    DateTimeOffset? LastLoginAt,
    bool TwoFactorEnabled,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt);

public sealed record UserDetailDto(
    Guid Id,
    string UserName,
    string FullName,
    string FirstName,
    string LastName,
    string? Email,
    string? MobileNumber,
    string? Designation,
    string Status,
    bool IsActive,
    bool IsSystemAdmin,
    Guid? ClientId,
    string? ClientName,
    int? RoleId,
    string? RoleName,
    IReadOnlyList<UserAssignedSiteDto> AssignedSites,
    DateTimeOffset? LastLoginAt,
    bool TwoFactorEnabled,
    int FailedLoginCount,
    DateTimeOffset? LockoutEnd,
    string? InvitationTokenHash,
    DateTimeOffset? InvitationExpiry,
    string? InvitedBy,
    string? InvitationStatus,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt);

public sealed record UserSummaryCountItemDto(int Count, int ChangeInRange);

public sealed record UserSummaryCountsDto(
    UserSummaryCountItemDto Total,
    UserSummaryCountItemDto Active,
    UserSummaryCountItemDto Inactive,
    UserSummaryCountItemDto Locked);

public sealed record UserQueryFilter(
    int Page = 1,
    int PageSize = 10,
    string? Sort = null,
    string? Search = null,
    string? Status = null,
    int? RoleId = null,
    string? Role = null,
    Guid? ClientId = null,
    Guid? SiteId = null,
    DateTimeOffset? From = null,
    DateTimeOffset? To = null);
