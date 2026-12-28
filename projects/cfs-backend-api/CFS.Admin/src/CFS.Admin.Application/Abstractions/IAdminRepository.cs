using CFS.Admin.Application.Clients;
using CFS.Admin.Application.Common;
using CFS.Admin.Application.Dashboard;
using CFS.Admin.Application.Roles;
using CFS.Admin.Application.Sites;
using CFS.Admin.Application.Users;
using CFS.Admin.Domain;

namespace CFS.Admin.Application.Abstractions;

public interface IAdminRepository
{
    Task<Client?> GetClientAsync(Guid id, bool tracking = true, CancellationToken ct = default);
    Task<IReadOnlyList<Client>> GetAllClientsAsync(CancellationToken ct = default);
    Task<IReadOnlyList<Client>> GetAccessibleClientsAsync(long userDatabaseId, CancellationToken ct = default);
    void AddClient(Client client);
    Task DeactivateSitesForClientAsync(long clientDatabaseId, CancellationToken ct = default);

    Task<Site?> GetSiteAsync(Guid id, bool includeClient = false, bool tracking = true, CancellationToken ct = default);
    async Task<IReadOnlyList<Site>> GetSitesByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default)
    {
        var list = new List<Site>();
        foreach (var id in ids)
        {
            var site = await GetSiteAsync(id, false, true, ct);
            if (site is not null) list.Add(site);
        }
        return list;
    }
    Task<IReadOnlyList<Site>> GetSitesByClientAsync(long clientDatabaseId, CancellationToken ct = default);
    Task<IReadOnlyList<Site>> GetAccessibleSitesAsync(long userDatabaseId, bool isSystemAdmin, CancellationToken ct = default);
    Task<bool> SiteCodeExistsAsync(long clientDatabaseId, string code, Guid? exceptSiteId = null, CancellationToken ct = default);
    void AddSite(Site site);

    Task<User?> GetUserAsync(Guid id, UserLoad load = UserLoad.Basic, bool tracking = true, CancellationToken ct = default);
    async Task<IReadOnlyList<User>> GetUsersByIdsAsync(IReadOnlyCollection<Guid> ids, bool tracking = true, CancellationToken ct = default)
    {
        var list = new List<User>();
        foreach (var id in ids)
        {
            var u = await GetUserAsync(id, UserLoad.Basic, tracking, ct);
            if (u is not null) list.Add(u);
        }
        return list;
    }
    Task<User?> GetUserByNormalizedLoginAsync(string normalized, CancellationToken ct = default);
    Task<IReadOnlyList<User>> GetUsersByClientAsync(long clientDatabaseId, CancellationToken ct = default);
    Task<IReadOnlyList<User>> GetUsersBySiteAsync(long siteDatabaseId, CancellationToken ct = default);
    async Task<IReadOnlyList<User>> GetUsersBySitesAsync(IReadOnlyCollection<long> siteDatabaseIds, CancellationToken ct = default)
    {
        var list = new List<User>();
        foreach (var id in siteDatabaseIds)
            list.AddRange(await GetUsersBySiteAsync(id, ct));
        return list.DistinctBy(x => x.Id).ToList();
    }
    Task<bool> UserNameExistsAsync(string normalizedUserName, Guid? exceptUserId = null, CancellationToken ct = default);
    Task<bool> EmailExistsAsync(string normalizedEmail, Guid? exceptUserId = null, CancellationToken ct = default);
    void AddUser(User user);

    Task<Role?> GetRoleAsync(string name, RoleScope scope, CancellationToken ct = default);
    Task<IReadOnlyList<Role>> GetRolesAsync(CancellationToken ct = default);
    Task<Role?> GetRoleByIdAsync(int id, bool includePermissions = false, CancellationToken ct = default);
    Task<IReadOnlyList<RoleDto>> GetDetailedRolesAsync(CancellationToken ct = default);
    Task<RoleDto?> GetDetailedRoleAsync(int id, CancellationToken ct = default);
    Task<bool> RoleDisplayNameExistsAsync(string displayName, RoleScope scope, int? exceptRoleId = null, CancellationToken ct = default);
    Task<int> GetRoleAssignedUserCountAsync(int roleId, CancellationToken ct = default);
    void AddRole(Role role);
    void DeleteRole(Role role);
    Task<IReadOnlyList<Permission>> GetPermissionsAsync(string? portal = null, CancellationToken ct = default);
    Task<IReadOnlyList<string>> ValidatePermissionCodesAsync(IEnumerable<string> codes, CancellationToken ct = default);
    Task UpdateRolePermissionsAsync(int roleId, IEnumerable<string> permissionCodes, CancellationToken ct = default);
    Task<int> BumpTokenVersionForRoleUsersAsync(int roleId, CancellationToken ct = default);
    Task<IReadOnlyList<string>> GetUserEffectivePermissionsAsync(long userDatabaseId, bool isSystemAdmin, CancellationToken ct = default);

    Task<bool> HasClientRoleAsync(long userDatabaseId, long clientDatabaseId, string role, CancellationToken ct = default);
    Task<IReadOnlyList<string>> GetSiteRoleNamesAsync(long userDatabaseId, long siteDatabaseId, CancellationToken ct = default);
    Task<UserAccessSnapshot> GetUserAccessSnapshotAsync(long userDatabaseId, bool isSystemAdmin, CancellationToken ct = default);
    Task<UserClientRole?> GetClientRoleAssignmentAsync(long userDatabaseId, long clientDatabaseId, int roleId, bool activeOnly = false, CancellationToken ct = default);
    Task<UserSite?> GetSiteRoleAssignmentAsync(long userDatabaseId, long siteDatabaseId, int roleId, bool activeOnly = false, CancellationToken ct = default);
    void AddClientRole(UserClientRole assignment);
    void AddSiteRole(UserSite assignment);

    Task<RefreshToken?> GetRefreshTokenByHashAsync(string hash, CancellationToken ct = default);
    void AddRefreshToken(RefreshToken token);
    Task RevokeRefreshFamilyAsync(Guid familyId, string? ip, CancellationToken ct = default);
    Task RevokeRefreshTokensForUserAsync(long userDatabaseId, string? ip, CancellationToken ct = default);

    Task<PasswordResetToken?> GetPasswordResetTokenByHashAsync(string hash, CancellationToken ct = default);
    Task InvalidatePasswordResetTokensAsync(long userDatabaseId, CancellationToken ct = default);
    void AddPasswordResetToken(PasswordResetToken token);

    // Dashboard methods
    Task<DashboardSummaryDto> GetDashboardSummaryAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken ct = default);
    Task<IReadOnlyList<TenantGrowthPointDto>> GetTenantGrowthAsync(int months, CancellationToken ct = default);
    Task<IReadOnlyList<ActiveUsersTrendPointDto>> GetActiveUsersTrendAsync(int months, CancellationToken ct = default);
    Task<SitesByStatusDto> GetSitesByStatusAsync(CancellationToken ct = default);
    Task<IReadOnlyList<RecentActivityDto>> GetRecentActivityAsync(int limit, CancellationToken ct = default);
    Task<NotificationListDto> GetNotificationsAsync(Guid? userId, CancellationToken ct = default);
    Task<bool> MarkNotificationReadAsync(Guid id, Guid? userId, CancellationToken ct = default);
    Task MarkAllNotificationsReadAsync(Guid? userId, CancellationToken ct = default);

    // Client/Tenant methods
    Task<PagedResult<ClientDetailDto>> GetClientsPagedAsync(ClientQueryFilter filter, CancellationToken ct = default);
    Task<ClientSummaryCountsDto> GetClientsSummaryAsync(DateTimeOffset? from, DateTimeOffset? to, CancellationToken ct = default);
    Task<ClientDetailDto?> GetClientDetailAsync(Guid id, CancellationToken ct = default);
    Task<bool> ClientCodeExistsAsync(string code, Guid? exceptClientId = null, CancellationToken ct = default);
    Task<bool> ClientNameExistsAsync(string name, Guid? exceptClientId = null, CancellationToken ct = default);
    Task UpdateClientLogoAsync(Guid id, string? logoKey, CancellationToken ct = default);
    Task UpdateClientStatusAsync(Guid id, string status, CancellationToken ct = default);

    // Site methods
    Task<PagedResult<SiteDetailDto>> GetSitesPagedAsync(SiteQueryFilter filter, CancellationToken ct = default);
    Task<SiteSummaryCountsDto> GetSitesSummaryAsync(DateTimeOffset? from, DateTimeOffset? to, Guid? clientId = null, CancellationToken ct = default);
    Task<SiteDetailDto?> GetSiteDetailAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<SiteLocationDto>> GetSiteLocationsAsync(Guid siteId, CancellationToken ct = default);
    Task<SiteLocation?> GetSiteLocationAsync(Guid siteId, Guid locId, CancellationToken ct = default);
    void AddSiteLocation(SiteLocation location);
    Task<IReadOnlyList<SiteAssignedUserDto>> GetSiteAssignedUsersAsync(Guid siteId, CancellationToken ct = default);
    Task RemoveSiteUserAssignmentAsync(Guid siteId, Guid userId, CancellationToken ct = default);

    // User methods
    Task<PagedResult<UserListItemDto>> GetUsersPagedAsync(UserQueryFilter filter, CancellationToken ct = default);
    Task<UserSummaryCountsDto> GetUsersSummaryAsync(DateTimeOffset? from, DateTimeOffset? to, Guid? clientId = null, CancellationToken ct = default);
    Task<UserDetailDto?> GetUserDetailAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<RecentActivityDto>> GetUserActivityAsync(Guid userId, int limit = 20, CancellationToken ct = default);
    Task<int> BulkUpdateUserStatusAsync(IEnumerable<Guid> userIds, bool active, string status, CancellationToken ct = default);
    Task UnlockUserAsync(Guid id, CancellationToken ct = default);
    Task<int> GetActiveSuperAdminCountAsync(CancellationToken ct = default);
}
