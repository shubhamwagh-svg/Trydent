using CFS.Admin.Application.Abstractions;
using CFS.Admin.Application.Clients;
using CFS.Admin.Application.Common;
using CFS.Admin.Application.Dashboard;
using CFS.Admin.Application.Roles;
using CFS.Admin.Application.Sites;
using CFS.Admin.Application.Users;
using CFS.Admin.Domain;
using Microsoft.EntityFrameworkCore;

namespace CFS.Admin.Infrastructure;

public sealed class AdminRepository(AdminDbContext db) : IAdminRepository
{
    public Task<Client?> GetClientAsync(Guid id, bool tracking = true, CancellationToken ct = default)
        => Q(db.Clients, tracking).FirstOrDefaultAsync(x => x.Id == id, ct);

    public async Task<IReadOnlyList<Client>> GetAllClientsAsync(CancellationToken ct = default)
        => await db.Clients.AsNoTracking().OrderBy(x => x.Name).ToListAsync(ct);

    public async Task<IReadOnlyList<Client>> GetAccessibleClientsAsync(long userDatabaseId, CancellationToken ct = default)
    {
        var clientIds = await db.UserClientRoles.AsNoTracking().Where(x => x.UserDatabaseId == userDatabaseId && x.IsActive)
            .Select(x => x.ClientDatabaseId)
            .Concat(db.UserSites.AsNoTracking().Where(x => x.UserDatabaseId == userDatabaseId && x.IsActive).Select(x => x.Site.ClientDatabaseId))
            .Distinct().ToListAsync(ct);
        return await db.Clients.AsNoTracking().Where(x => clientIds.Contains(x.DatabaseId)).OrderBy(x => x.Name).ToListAsync(ct);
    }

    public void AddClient(Client client) => db.Clients.Add(client);

    public Task DeactivateSitesForClientAsync(long clientDatabaseId, CancellationToken ct = default)
        => db.Sites.Where(x => x.ClientDatabaseId == clientDatabaseId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.IsActive, false).SetProperty(x => x.Status, "Inactive").SetProperty(x => x.UpdatedAt, DateTimeOffset.UtcNow), ct);

    public Task<Site?> GetSiteAsync(Guid id, bool includeClient = false, bool tracking = true, CancellationToken ct = default)
    {
        IQueryable<Site> q = Q(db.Sites, tracking);
        if (includeClient) q = q.Include(x => x.Client);
        return q.FirstOrDefaultAsync(x => x.Id == id, ct);
    }

    public async Task<IReadOnlyList<Site>> GetSitesByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default)
    {
        if (ids.Count == 0) return [];
        var distinct = ids.Distinct().ToArray();
        return await db.Sites.Where(x => distinct.Contains(x.Id)).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<Site>> GetSitesByClientAsync(long clientDatabaseId, CancellationToken ct = default)
        => await db.Sites.AsNoTracking().Where(x => x.ClientDatabaseId == clientDatabaseId).OrderBy(x => x.Name).ToListAsync(ct);

    public async Task<IReadOnlyList<Site>> GetAccessibleSitesAsync(long userDatabaseId, bool isSystemAdmin, CancellationToken ct = default)
    {
        if (isSystemAdmin)
            return await db.Sites.AsNoTracking().Include(x => x.Client).Where(x => x.IsActive && x.Client.IsActive).OrderBy(x => x.Client.Name).ThenBy(x => x.Name).ToListAsync(ct);
        var clientAdminIds = await db.UserClientRoles.AsNoTracking()
            .Where(x => x.UserDatabaseId == userDatabaseId && x.IsActive && x.Role.Name == SystemRoles.ClientAdmin)
            .Select(x => x.ClientDatabaseId).ToListAsync(ct);
        var siteIds = await db.UserSites.AsNoTracking().Where(x => x.UserDatabaseId == userDatabaseId && x.IsActive)
            .Select(x => x.SiteDatabaseId).ToListAsync(ct);
        return await db.Sites.AsNoTracking().Include(x => x.Client)
            .Where(x => x.IsActive && x.Client.IsActive && (clientAdminIds.Contains(x.ClientDatabaseId) || siteIds.Contains(x.DatabaseId)))
            .OrderBy(x => x.Client.Name).ThenBy(x => x.Name).ToListAsync(ct);
    }

    public Task<bool> SiteCodeExistsAsync(long clientDatabaseId, string code, Guid? exceptSiteId = null, CancellationToken ct = default)
        => db.Sites.AsNoTracking().AnyAsync(x => x.ClientDatabaseId == clientDatabaseId && x.Code == code && (!exceptSiteId.HasValue || x.Id != exceptSiteId.Value), ct);

    public void AddSite(Site site) => db.Sites.Add(site);

    public Task<User?> GetUserAsync(Guid id, UserLoad load = UserLoad.Basic, bool tracking = true, CancellationToken ct = default)
    {
        IQueryable<User> q = Q(db.Users, tracking);
        if (load.HasFlag(UserLoad.Memberships))
            q = q.Include(x => x.ClientRoles).ThenInclude(x => x.Role)
                 .Include(x => x.ClientRoles).ThenInclude(x => x.Client)
                 .Include(x => x.UserSites).ThenInclude(x => x.Role)
                 .Include(x => x.UserSites).ThenInclude(x => x.Site).ThenInclude(x => x.Client)
                 .AsSplitQuery();
        if (load.HasFlag(UserLoad.Credential))
            q = q.Include(x => x.Credential);
        return q.FirstOrDefaultAsync(x => x.Id == id, ct);
    }

    public async Task<IReadOnlyList<User>> GetUsersByIdsAsync(IReadOnlyCollection<Guid> ids, bool tracking = true, CancellationToken ct = default)
    {
        if (ids.Count == 0) return [];
        var distinct = ids.Distinct().ToArray();
        return await Q(db.Users, tracking).Where(x => distinct.Contains(x.Id)).ToListAsync(ct);
    }

    public Task<User?> GetUserByNormalizedLoginAsync(string normalized, CancellationToken ct = default)
        => db.Users.Include(x => x.Credential)
            .FirstOrDefaultAsync(x => x.NormalizedUserName == normalized || (x.NormalizedEmail != null && x.NormalizedEmail == normalized), ct);

    public async Task<IReadOnlyList<User>> GetUsersByClientAsync(long clientDatabaseId, CancellationToken ct = default)
    {
        var userIds = await db.UserClientRoles.AsNoTracking()
            .Where(x => x.ClientDatabaseId == clientDatabaseId)
            .Select(x => x.UserDatabaseId)
            .Concat(db.UserSites.AsNoTracking().Where(x => x.Site.ClientDatabaseId == clientDatabaseId).Select(x => x.UserDatabaseId))
            .Distinct().ToListAsync(ct);

        return await db.Users.AsNoTracking()
            .Include(x => x.ClientRoles).ThenInclude(x => x.Role)
            .Include(x => x.UserSites).ThenInclude(x => x.Role)
            .Include(x => x.UserSites).ThenInclude(x => x.Site)
            .AsSplitQuery()
            .Where(x => userIds.Contains(x.DatabaseId))
            .OrderBy(x => x.UserName).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<User>> GetUsersBySiteAsync(long siteDatabaseId, CancellationToken ct = default)
    {
        return await GetUsersBySitesAsync([siteDatabaseId], ct);
    }

    public async Task<IReadOnlyList<User>> GetUsersBySitesAsync(IReadOnlyCollection<long> siteDatabaseIds, CancellationToken ct = default)
    {
        if (siteDatabaseIds.Count == 0) return [];
        var distinctSiteDbIds = siteDatabaseIds.Distinct().ToArray();
        var userIds = await db.UserSites.AsNoTracking()
            .Where(x => distinctSiteDbIds.Contains(x.SiteDatabaseId) && x.IsActive)
            .Select(x => x.UserDatabaseId)
            .Distinct().ToListAsync(ct);

        if (userIds.Count == 0) return [];

        return await db.Users.AsNoTracking()
            .Include(x => x.ClientRoles).ThenInclude(x => x.Role)
            .Include(x => x.UserSites).ThenInclude(x => x.Role)
            .Include(x => x.UserSites).ThenInclude(x => x.Site)
            .AsSplitQuery()
            .Where(x => userIds.Contains(x.DatabaseId))
            .OrderBy(x => x.UserName).ToListAsync(ct);
    }

    public Task<bool> UserNameExistsAsync(string normalizedUserName, Guid? exceptUserId = null, CancellationToken ct = default)
        => db.Users.AsNoTracking().AnyAsync(x => x.NormalizedUserName == normalizedUserName && (!exceptUserId.HasValue || x.Id != exceptUserId.Value), ct);

    public Task<bool> EmailExistsAsync(string normalizedEmail, Guid? exceptUserId = null, CancellationToken ct = default)
        => db.Users.AsNoTracking().AnyAsync(x => x.NormalizedEmail == normalizedEmail && (!exceptUserId.HasValue || x.Id != exceptUserId.Value), ct);

    public void AddUser(User user) => db.Users.Add(user);

    public Task<Role?> GetRoleAsync(string name, RoleScope scope, CancellationToken ct = default)
        => db.Roles.FirstOrDefaultAsync(x => x.Name == name && x.Scope == scope, ct);

    public async Task<IReadOnlyList<Role>> GetRolesAsync(CancellationToken ct = default)
        => await db.Roles.AsNoTracking().OrderBy(x => x.Id).ToListAsync(ct);

    public Task<Role?> GetRoleByIdAsync(int id, bool includePermissions = false, CancellationToken ct = default)
    {
        var q = db.Roles.AsQueryable();
        if (includePermissions)
        {
            q = q.Include(x => x.RolePermissions).ThenInclude(x => x.Permission);
        }
        return q.FirstOrDefaultAsync(x => x.Id == id, ct);
    }

    public async Task<IReadOnlyList<RoleDto>> GetDetailedRolesAsync(CancellationToken ct = default)
    {
        var roles = await db.Roles.AsNoTracking()
            .Include(x => x.RolePermissions)
            .ThenInclude(x => x.Permission)
            .AsSplitQuery()
            .OrderBy(x => x.Id)
            .ToListAsync(ct);

        var userCountByRole = await db.UserClientRoles.AsNoTracking()
            .Where(x => x.IsActive)
            .Select(x => new { x.RoleId, x.UserDatabaseId })
            .Union(db.UserSites.AsNoTracking()
                .Where(x => x.IsActive)
                .Select(x => new { x.RoleId, x.UserDatabaseId }))
            .GroupBy(x => x.RoleId)
            .Select(g => new { RoleId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.RoleId, x => x.Count, ct);

        var systemAdminCount = await db.Users.AsNoTracking().CountAsync(x => x.IsSystemAdmin && x.IsActive, ct);

        var allPermissionCodes = roles.Any(r => r.FullAccess)
            ? await db.Permissions.AsNoTracking().OrderBy(p => p.DisplayOrder).Select(p => p.Code).ToListAsync(ct)
            : new List<string>();

        var list = new List<RoleDto>(roles.Count);
        foreach (var r in roles)
        {
            int userCount = 0;
            if (r.Name == SystemRoles.SystemAdmin)
            {
                userCount = systemAdminCount;
            }
            else if (userCountByRole.TryGetValue(r.Id, out var count))
            {
                userCount = count;
            }

            IReadOnlyList<string> permissions;
            if (r.FullAccess)
            {
                permissions = allPermissionCodes;
            }
            else
            {
                permissions = r.RolePermissions
                    .OrderBy(rp => rp.Permission.DisplayOrder)
                    .Select(rp => rp.Permission.Code)
                    .Distinct()
                    .ToList();
            }

            list.Add(new RoleDto(
                r.Id,
                r.Name,
                r.DisplayName,
                r.Scope.ToString(),
                r.Description,
                r.IsSystem,
                r.FullAccess,
                userCount,
                permissions));
        }

        return list;
    }

    public async Task<RoleDto?> GetDetailedRoleAsync(int id, CancellationToken ct = default)
    {
        var r = await db.Roles.AsNoTracking()
            .Include(x => x.RolePermissions)
            .ThenInclude(x => x.Permission)
            .FirstOrDefaultAsync(x => x.Id == id, ct);

        if (r is null) return null;

        int userCount = await GetRoleAssignedUserCountAsync(id, ct);

        IReadOnlyList<string> permissions;
        if (r.FullAccess)
        {
            permissions = await db.Permissions.AsNoTracking()
                .OrderBy(p => p.DisplayOrder)
                .Select(p => p.Code)
                .ToListAsync(ct);
        }
        else
        {
            permissions = r.RolePermissions
                .OrderBy(rp => rp.Permission.DisplayOrder)
                .Select(rp => rp.Permission.Code)
                .Distinct()
                .ToList();
        }

        return new RoleDto(
            r.Id,
            r.Name,
            r.DisplayName,
            r.Scope.ToString(),
            r.Description,
            r.IsSystem,
            r.FullAccess,
            userCount,
            permissions);
    }

    public Task<bool> RoleDisplayNameExistsAsync(string displayName, RoleScope scope, int? exceptRoleId = null, CancellationToken ct = default)
    {
        var trimmed = displayName.Trim().ToLowerInvariant();
        return db.Roles.AsNoTracking().AnyAsync(x => 
            x.Scope == scope && 
            x.DisplayName.ToLower() == trimmed && 
            (!exceptRoleId.HasValue || x.Id != exceptRoleId.Value), ct);
    }

    public async Task<int> GetRoleAssignedUserCountAsync(int roleId, CancellationToken ct = default)
    {
        var role = await db.Roles.AsNoTracking().FirstOrDefaultAsync(x => x.Id == roleId, ct);
        if (role is null) return 0;
        if (role.Name == SystemRoles.SystemAdmin)
        {
            return await db.Users.AsNoTracking().CountAsync(x => x.IsSystemAdmin && x.IsActive, ct);
        }

        return await db.UserClientRoles.AsNoTracking()
            .Where(x => x.RoleId == roleId && x.IsActive)
            .Select(x => x.UserDatabaseId)
            .Union(db.UserSites.AsNoTracking()
                .Where(x => x.RoleId == roleId && x.IsActive)
                .Select(x => x.UserDatabaseId))
            .CountAsync(ct);
    }

    public void AddRole(Role role) => db.Roles.Add(role);
    public void DeleteRole(Role role) => db.Roles.Remove(role);

    public async Task<IReadOnlyList<Permission>> GetPermissionsAsync(string? portal = null, CancellationToken ct = default)
    {
        var q = db.Permissions.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(portal))
        {
            var pLower = portal.Trim().ToLowerInvariant();
            q = q.Where(x => x.Portal.ToLower() == pLower);
        }
        return await q.OrderBy(x => x.Portal).ThenBy(x => x.DisplayOrder).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<string>> ValidatePermissionCodesAsync(IEnumerable<string> codes, CancellationToken ct = default)
    {
        var codeList = codes.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (codeList.Count == 0) return Array.Empty<string>();

        var existingCodes = await db.Permissions.AsNoTracking()
            .Where(p => codeList.Contains(p.Code))
            .Select(p => p.Code)
            .ToListAsync(ct);

        var existingSet = new HashSet<string>(existingCodes, StringComparer.OrdinalIgnoreCase);
        return codeList.Where(c => !existingSet.Contains(c)).ToList();
    }

    public async Task UpdateRolePermissionsAsync(int roleId, IEnumerable<string> permissionCodes, CancellationToken ct = default)
    {
        var codeList = permissionCodes.Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        var existing = await db.RolePermissions.Where(rp => rp.RoleId == roleId).ToListAsync(ct);
        db.RolePermissions.RemoveRange(existing);

        if (codeList.Count > 0)
        {
            var permissions = await db.Permissions.Where(p => codeList.Contains(p.Code)).ToListAsync(ct);
            foreach (var perm in permissions)
            {
                db.RolePermissions.Add(new RolePermission { RoleId = roleId, PermissionId = perm.Id });
            }
        }

        var role = await db.Roles.FirstOrDefaultAsync(x => x.Id == roleId, ct);
        if (role is not null)
        {
            role.UpdatedAt = DateTimeOffset.UtcNow;
        }

        await db.SaveChangesAsync(ct);
    }

    public async Task<int> BumpTokenVersionForRoleUsersAsync(int roleId, CancellationToken ct = default)
    {
        var role = await db.Roles.AsNoTracking().FirstOrDefaultAsync(x => x.Id == roleId, ct);
        if (role is null) return 0;

        List<long> userIds;
        if (role.Name == SystemRoles.SystemAdmin)
        {
            userIds = await db.Users.AsNoTracking().Where(x => x.IsSystemAdmin).Select(x => x.DatabaseId).ToListAsync(ct);
        }
        else
        {
            var clientUserIds = await db.UserClientRoles.AsNoTracking()
                .Where(x => x.RoleId == roleId)
                .Select(x => x.UserDatabaseId)
                .ToListAsync(ct);
            var siteUserIds = await db.UserSites.AsNoTracking()
                .Where(x => x.RoleId == roleId)
                .Select(x => x.UserDatabaseId)
                .ToListAsync(ct);
            userIds = clientUserIds.Concat(siteUserIds).Distinct().ToList();
        }

        if (userIds.Count == 0) return 0;

        return await db.Users.Where(u => userIds.Contains(u.DatabaseId))
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.TokenVersion, u => u.TokenVersion + 1), ct);
    }

    public async Task<IReadOnlyList<string>> GetUserEffectivePermissionsAsync(long userDatabaseId, bool isSystemAdmin, CancellationToken ct = default)
    {
        var assignedRoleIds = await db.UserClientRoles.AsNoTracking()
            .Where(x => x.UserDatabaseId == userDatabaseId && x.IsActive && x.Client.IsActive)
            .Select(x => x.RoleId)
            .Concat(db.UserSites.AsNoTracking()
                .Where(x => x.UserDatabaseId == userDatabaseId && x.IsActive && x.Site.IsActive && x.Site.Client.IsActive)
                .Select(x => x.RoleId))
            .Distinct()
            .ToListAsync(ct);

        var anyFullAccess = assignedRoleIds.Count > 0 && await db.Roles.AsNoTracking()
            .AnyAsync(r => assignedRoleIds.Contains(r.Id) && r.FullAccess, ct);

        if (isSystemAdmin || anyFullAccess)
        {
            var explicitHoldPerms = assignedRoleIds.Count == 0
                ? new List<string>()
                : await db.RolePermissions.AsNoTracking()
                    .Where(rp => assignedRoleIds.Contains(rp.RoleId)
                        && (rp.Permission.Code == Permissions.CustomsHoldCreate
                            || rp.Permission.Code == Permissions.CustomsHoldRelease))
                    .Select(rp => rp.Permission.Code)
                    .Distinct()
                    .ToListAsync(ct);

            var allGeneralPerms = await db.Permissions.AsNoTracking()
                .Where(p => p.Code != Permissions.CustomsHoldCreate
                    && p.Code != Permissions.CustomsHoldRelease)
                .Select(p => p.Code)
                .Distinct()
                .ToListAsync(ct);

            return allGeneralPerms
                .Concat(explicitHoldPerms)
                .Distinct(StringComparer.Ordinal)
                .ToList();
        }

        if (assignedRoleIds.Count == 0) return Array.Empty<string>();

        var permissions = await db.RolePermissions.AsNoTracking()
            .Where(rp => assignedRoleIds.Contains(rp.RoleId))
            .Select(rp => rp.Permission.Code)
            .Distinct()
            .ToListAsync(ct);

        return permissions;
    }

    public Task<bool> HasClientRoleAsync(long userDatabaseId, long clientDatabaseId, string role, CancellationToken ct = default)
        => db.UserClientRoles.AsNoTracking().AnyAsync(x => x.UserDatabaseId == userDatabaseId && x.ClientDatabaseId == clientDatabaseId && x.IsActive && x.Role.Name == role, ct);

    public async Task<IReadOnlyList<string>> GetSiteRoleNamesAsync(long userDatabaseId, long siteDatabaseId, CancellationToken ct = default)
        => await db.UserSites.AsNoTracking().Where(x => x.UserDatabaseId == userDatabaseId && x.SiteDatabaseId == siteDatabaseId && x.IsActive).Select(x => x.Role.Name).ToListAsync(ct);

    public async Task<UserAccessSnapshot> GetUserAccessSnapshotAsync(long userDatabaseId, bool isSystemAdmin, CancellationToken ct = default)
    {
        var clientRoles = await db.UserClientRoles.AsNoTracking()
            .Where(x => x.UserDatabaseId == userDatabaseId && x.IsActive && x.Client.IsActive)
            .Select(x => new ScopedClientRole(x.Client.Id, x.Role.Name))
            .ToListAsync(ct);

        var siteRoles = await db.UserSites.AsNoTracking()
            .Where(x => x.UserDatabaseId == userDatabaseId && x.IsActive && x.Site.IsActive && x.Site.Client.IsActive)
            .Select(x => new ScopedSiteRole(x.Site.Client.Id, x.Site.Id, x.Role.Name))
            .ToListAsync(ct);

        var roles = clientRoles.Select(x => x.Role)
            .Concat(siteRoles.Select(x => x.Role))
            .Concat(isSystemAdmin ? new[] { SystemRoles.SystemAdmin } : Array.Empty<string>())
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        var clientIds = clientRoles.Select(x => x.ClientId)
            .Concat(siteRoles.Select(x => x.ClientId))
            .Distinct()
            .ToArray();
        var siteIds = siteRoles.Select(x => x.SiteId).Distinct().ToArray();

        var effectivePermissions = await GetUserEffectivePermissionsAsync(userDatabaseId, isSystemAdmin, ct);

        return new UserAccessSnapshot(roles, clientIds, siteIds, clientRoles, siteRoles, effectivePermissions);
    }

    public Task<UserClientRole?> GetClientRoleAssignmentAsync(long userDatabaseId, long clientDatabaseId, int roleId, bool activeOnly = false, CancellationToken ct = default)
        => db.UserClientRoles.FirstOrDefaultAsync(x => x.UserDatabaseId == userDatabaseId && x.ClientDatabaseId == clientDatabaseId && x.RoleId == roleId && (!activeOnly || x.IsActive), ct);

    public Task<UserSite?> GetSiteRoleAssignmentAsync(long userDatabaseId, long siteDatabaseId, int roleId, bool activeOnly = false, CancellationToken ct = default)
        => db.UserSites.FirstOrDefaultAsync(x => x.UserDatabaseId == userDatabaseId && x.SiteDatabaseId == siteDatabaseId && x.RoleId == roleId && (!activeOnly || x.IsActive), ct);

    public void AddClientRole(UserClientRole assignment) => db.UserClientRoles.Add(assignment);
    public void AddSiteRole(UserSite assignment) => db.UserSites.Add(assignment);

    public Task<RefreshToken?> GetRefreshTokenByHashAsync(string hash, CancellationToken ct = default)
        => db.RefreshTokens.Include(x => x.User).FirstOrDefaultAsync(x => x.TokenHash == hash, ct);

    public void AddRefreshToken(RefreshToken token) => db.RefreshTokens.Add(token);

    public Task RevokeRefreshFamilyAsync(Guid familyId, string? ip, CancellationToken ct = default)
        => db.RefreshTokens.Where(x => x.FamilyId == familyId && x.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, DateTimeOffset.UtcNow).SetProperty(x => x.RevokedByIp, ip), ct);

    public Task RevokeRefreshTokensForUserAsync(long userDatabaseId, string? ip, CancellationToken ct = default)
        => db.RefreshTokens.Where(x => x.UserDatabaseId == userDatabaseId && x.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, DateTimeOffset.UtcNow).SetProperty(x => x.RevokedByIp, ip), ct);

    public Task<PasswordResetToken?> GetPasswordResetTokenByHashAsync(string hash, CancellationToken ct = default)
        => db.PasswordResetTokens.Include(x => x.User).ThenInclude(x => x.Credential).FirstOrDefaultAsync(x => x.TokenHash == hash, ct);

    public Task InvalidatePasswordResetTokensAsync(long userDatabaseId, CancellationToken ct = default)
        => db.PasswordResetTokens.Where(x => x.UserDatabaseId == userDatabaseId && x.UsedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.UsedAt, DateTimeOffset.UtcNow), ct);

    public void AddPasswordResetToken(PasswordResetToken token) => db.PasswordResetTokens.Add(token);

    // ============================================================
    // Dashboard Implementations
    // ============================================================

    public async Task<DashboardSummaryDto> GetDashboardSummaryAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken ct = default)
    {
        var duration = to - from;
        if (duration <= TimeSpan.Zero) duration = TimeSpan.FromDays(30);
        var prevFrom = from - duration;
        var prevTo = from;

        var clientStats = await db.Clients.AsNoTracking()
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Total = g.Count(),
                Added = g.Count(x => x.CreatedAt >= from && x.CreatedAt < to)
            })
            .FirstOrDefaultAsync(ct);

        var siteStats = await db.Sites.AsNoTracking()
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Total = g.Count(),
                Added = g.Count(x => x.CreatedAt >= from && x.CreatedAt < to)
            })
            .FirstOrDefaultAsync(ct);

        var userStats = await db.Users.AsNoTracking()
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Active = g.Count(x => x.IsActive),
                CurrentAdded = g.Count(x => x.CreatedAt >= from && x.CreatedAt < to),
                PrevAdded = g.Count(x => x.CreatedAt >= prevFrom && x.CreatedAt < prevTo)
            })
            .FirstOrDefaultAsync(ct);

        var totalTenants = clientStats?.Total ?? 0;
        var tenantsAdded = clientStats?.Added ?? 0;
        var totalSites = siteStats?.Total ?? 0;
        var sitesAdded = siteStats?.Added ?? 0;
        var activeUsers = userStats?.Active ?? 0;
        var currentUsersAdded = userStats?.CurrentAdded ?? 0;
        var prevUsersAdded = userStats?.PrevAdded ?? 0;

        double activeUsersChange = prevUsersAdded == 0
            ? (currentUsersAdded > 0 ? 100.0 : 0.0)
            : Math.Round(((double)(currentUsersAdded - prevUsersAdded) / prevUsersAdded) * 100.0, 1);

        var subValue = new DashboardSubscriptionValueDto(1200000m, "INR", "Active");

        return new DashboardSummaryDto(
            totalTenants,
            tenantsAdded,
            totalSites,
            sitesAdded,
            activeUsers,
            activeUsersChange,
            subValue);
    }

    public async Task<IReadOnlyList<TenantGrowthPointDto>> GetTenantGrowthAsync(int months, CancellationToken ct = default)
    {
        if (months <= 0) months = 6;
        var now = DateTimeOffset.UtcNow;
        var window = Enumerable.Range(0, months)
            .Select(offset =>
            {
                var target = now.AddMonths(-(months - 1 - offset));
                var start = new DateTimeOffset(target.Year, target.Month, 1, 0, 0, 0, TimeSpan.Zero);
                return (Start: start, End: start.AddMonths(1));
            })
            .ToList();

        var firstStart = window[0].Start;
        var lastEnd = window[^1].End;

        var running = await db.Clients.AsNoTracking().CountAsync(x => x.CreatedAt < firstStart, ct);
        var windowDates = await db.Clients.AsNoTracking()
            .Where(x => x.CreatedAt >= firstStart && x.CreatedAt < lastEnd)
            .Select(x => x.CreatedAt)
            .ToListAsync(ct);

        var points = new List<TenantGrowthPointDto>(months);
        foreach (var (monthStart, monthEnd) in window)
        {
            var newCount = windowDates.Count(d => d >= monthStart && d < monthEnd);
            running += newCount;
            points.Add(new TenantGrowthPointDto(monthStart.ToString("MMM yyyy"), newCount, running));
        }

        return points;
    }

    public async Task<IReadOnlyList<ActiveUsersTrendPointDto>> GetActiveUsersTrendAsync(int months, CancellationToken ct = default)
    {
        if (months <= 0) months = 6;
        var now = DateTimeOffset.UtcNow;
        var window = Enumerable.Range(0, months)
            .Select(offset =>
            {
                var target = now.AddMonths(-(months - 1 - offset));
                var start = new DateTimeOffset(target.Year, target.Month, 1, 0, 0, 0, TimeSpan.Zero);
                return (Start: start, End: start.AddMonths(1));
            })
            .ToList();

        var firstStart = window[0].Start;
        var lastEnd = window[^1].End;

        var running = await db.Users.AsNoTracking().CountAsync(x => x.IsActive && x.CreatedAt < firstStart, ct);
        var windowDates = await db.Users.AsNoTracking()
            .Where(x => x.IsActive && x.CreatedAt >= firstStart && x.CreatedAt < lastEnd)
            .Select(x => x.CreatedAt)
            .ToListAsync(ct);

        var points = new List<ActiveUsersTrendPointDto>(months);
        foreach (var (monthStart, monthEnd) in window)
        {
            running += windowDates.Count(d => d >= monthStart && d < monthEnd);
            points.Add(new ActiveUsersTrendPointDto(monthStart.ToString("MMM yyyy"), running));
        }

        return points;
    }

    public async Task<SitesByStatusDto> GetSitesByStatusAsync(CancellationToken ct = default)
    {
        var stats = await db.Sites.AsNoTracking()
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Active = g.Count(x => x.Status == "Active" || (x.Status == null && x.IsActive)),
                Maintenance = g.Count(x => x.Status == "Maintenance"),
                Inactive = g.Count(x => x.Status == "Inactive" || (x.Status == null && !x.IsActive)),
                Suspended = g.Count(x => x.Status == "Suspended"),
                Total = g.Count()
            })
            .FirstOrDefaultAsync(ct);

        return stats is null
            ? new SitesByStatusDto(0, 0, 0, 0, 0)
            : new SitesByStatusDto(stats.Active, stats.Maintenance, stats.Inactive, stats.Suspended, stats.Total);
    }

    public async Task<IReadOnlyList<RecentActivityDto>> GetRecentActivityAsync(int limit, CancellationToken ct = default)
    {
        if (limit <= 0) limit = 10;
        var logs = await db.AuditLogs.AsNoTracking()
            .OrderByDescending(x => x.Timestamp)
            .Take(limit)
            .Select(x => new { x.Id, x.EntityType, x.Action, x.Detail, x.EntityId, x.Timestamp })
            .ToListAsync(ct);

        return logs.Select(x => new RecentActivityDto(
            x.Id,
            x.EntityType,
            $"{x.EntityType} {x.Action}",
            x.Detail ?? $"{x.Action} on {x.EntityType} (ID: {x.EntityId ?? "N/A"})",
            x.Timestamp,
            ResolveIconKey(x.EntityType, x.Action))).ToList();
    }

    public async Task<NotificationListDto> GetNotificationsAsync(Guid? userId, CancellationToken ct = default)
    {
        var query = db.Notifications.AsNoTracking().Where(x => x.UserId == null || x.UserId == userId);
        var items = await query.OrderByDescending(x => x.CreatedAt).Take(25)
            .Select(x => new NotificationDto(x.Id, x.Title, x.Message, x.Type, x.IsRead, x.CreatedAt))
            .ToListAsync(ct);
        var unread = await query.CountAsync(x => !x.IsRead, ct);

        return new NotificationListDto(items, unread);
    }

    public async Task<bool> MarkNotificationReadAsync(Guid id, Guid? userId, CancellationToken ct = default)
    {
        var notif = await db.Notifications.FirstOrDefaultAsync(x => x.Id == id && (x.UserId == null || x.UserId == userId), ct);
        if (notif is null) return false;
        notif.IsRead = true;
        notif.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task MarkAllNotificationsReadAsync(Guid? userId, CancellationToken ct = default)
    {
        await db.Notifications.Where(x => !x.IsRead && (x.UserId == null || x.UserId == userId))
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.IsRead, true).SetProperty(x => x.UpdatedAt, DateTimeOffset.UtcNow), ct);
    }

    // ============================================================
    // Client / Tenant Implementations
    // ============================================================

    public async Task<PagedResult<ClientDetailDto>> GetClientsPagedAsync(ClientQueryFilter filter, CancellationToken ct = default)
    {
        var q = db.Clients.AsNoTracking().Include(x => x.Sites).AsQueryable();

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var s = filter.Search.Trim().ToLower();
            q = q.Where(x => x.Name.ToLower().Contains(s)
                || (x.Code != null && x.Code.ToLower().Contains(s))
                || (x.Domain != null && x.Domain.ToLower().Contains(s))
                || (x.ContactName != null && x.ContactName.ToLower().Contains(s))
                || (x.ContactEmail != null && x.ContactEmail.ToLower().Contains(s)));
        }

        if (!string.IsNullOrWhiteSpace(filter.Status))
        {
            q = q.Where(x => x.Status == filter.Status);
        }

        if (!string.IsNullOrWhiteSpace(filter.PlanId))
        {
            q = q.Where(x => x.PlanId == filter.PlanId);
        }

        if (filter.From.HasValue)
        {
            q = q.Where(x => x.CreatedAt >= filter.From.Value);
        }

        if (filter.To.HasValue)
        {
            q = q.Where(x => x.CreatedAt < filter.To.Value);
        }

        var total = await q.CountAsync(ct);

        q = filter.Sort?.ToLower() switch
        {
            "name_desc" => q.OrderByDescending(x => x.Name),
            "createdat_asc" => q.OrderBy(x => x.CreatedAt),
            "createdat_desc" => q.OrderByDescending(x => x.CreatedAt),
            _ => q.OrderBy(x => x.Name)
        };

        var page = filter.Page < 1 ? 1 : filter.Page;
        var pageSize = Math.Clamp(filter.PageSize < 1 ? 10 : filter.PageSize, 1, 500);

        var clients = await q.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);

        var clientDbIds = clients.Select(c => c.DatabaseId).ToList();
        var userCounts = await db.UserClientRoles.AsNoTracking()
            .Where(ucr => clientDbIds.Contains(ucr.ClientDatabaseId) && ucr.IsActive)
            .GroupBy(ucr => ucr.ClientDatabaseId)
            .Select(g => new { ClientId = g.Key, Count = g.Select(x => x.UserDatabaseId).Distinct().Count() })
            .ToDictionaryAsync(x => x.ClientId, x => x.Count, ct);

        var items = clients.Select(c =>
        {
            userCounts.TryGetValue(c.DatabaseId, out var uCount);
            return ToClientDetailDto(c, uCount);
        }).ToList();

        return new PagedResult<ClientDetailDto>(items, total);
    }

    public async Task<ClientSummaryCountsDto> GetClientsSummaryAsync(DateTimeOffset? from, DateTimeOffset? to, CancellationToken ct = default)
    {
        var f = from ?? DateTimeOffset.UtcNow.AddDays(-30);
        var t = to ?? DateTimeOffset.UtcNow;

        var stats = await db.Clients.AsNoTracking()
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Total = g.Count(),
                TotalChange = g.Count(x => x.CreatedAt >= f && x.CreatedAt < t),
                Active = g.Count(x => x.Status == "Active" || (x.Status == null && x.IsActive)),
                ActiveChange = g.Count(x => (x.Status == "Active" || (x.Status == null && x.IsActive)) && x.CreatedAt >= f && x.CreatedAt < t),
                Inactive = g.Count(x => x.Status == "Inactive" || (x.Status == null && !x.IsActive)),
                InactiveChange = g.Count(x => (x.Status == "Inactive" || (x.Status == null && !x.IsActive)) && x.CreatedAt >= f && x.CreatedAt < t),
                Suspended = g.Count(x => x.Status == "Suspended"),
                SuspendedChange = g.Count(x => x.Status == "Suspended" && x.CreatedAt >= f && x.CreatedAt < t),
                Pending = g.Count(x => x.Status == "Pending"),
                PendingChange = g.Count(x => x.Status == "Pending" && x.CreatedAt >= f && x.CreatedAt < t)
            })
            .FirstOrDefaultAsync(ct);

        return stats is null
            ? new ClientSummaryCountsDto(
                new ClientSummaryCountItemDto(0, 0),
                new ClientSummaryCountItemDto(0, 0),
                new ClientSummaryCountItemDto(0, 0),
                new ClientSummaryCountItemDto(0, 0),
                new ClientSummaryCountItemDto(0, 0))
            : new ClientSummaryCountsDto(
                new ClientSummaryCountItemDto(stats.Total, stats.TotalChange),
                new ClientSummaryCountItemDto(stats.Active, stats.ActiveChange),
                new ClientSummaryCountItemDto(stats.Inactive, stats.InactiveChange),
                new ClientSummaryCountItemDto(stats.Suspended, stats.SuspendedChange),
                new ClientSummaryCountItemDto(stats.Pending, stats.PendingChange));
    }

    public async Task<ClientDetailDto?> GetClientDetailAsync(Guid id, CancellationToken ct = default)
    {
        var client = await db.Clients.AsNoTracking()
            .Include(x => x.Sites)
            .FirstOrDefaultAsync(x => x.Id == id, ct);

        if (client is null) return null;

        var userCount = await db.UserClientRoles.AsNoTracking()
            .Where(x => x.ClientDatabaseId == client.DatabaseId && x.IsActive)
            .Select(x => x.UserDatabaseId)
            .Distinct().CountAsync(ct);

        return ToClientDetailDto(client, userCount);
    }

    public Task<bool> ClientCodeExistsAsync(string code, Guid? exceptClientId = null, CancellationToken ct = default)
        => db.Clients.AsNoTracking().AnyAsync(x => x.Code == code && (!exceptClientId.HasValue || x.Id != exceptClientId.Value), ct);

    public Task<bool> ClientNameExistsAsync(string name, Guid? exceptClientId = null, CancellationToken ct = default)
        => db.Clients.AsNoTracking().AnyAsync(x => x.Name.ToLower() == name.ToLower() && (!exceptClientId.HasValue || x.Id != exceptClientId.Value), ct);

    public Task UpdateClientLogoAsync(Guid id, string? logoKey, CancellationToken ct = default)
        => db.Clients.Where(x => x.Id == id)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.LogoKey, logoKey).SetProperty(x => x.UpdatedAt, DateTimeOffset.UtcNow), ct);

    public Task UpdateClientStatusAsync(Guid id, string status, CancellationToken ct = default)
        => db.Clients.Where(x => x.Id == id)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, status).SetProperty(x => x.IsActive, status == "Active").SetProperty(x => x.UpdatedAt, DateTimeOffset.UtcNow), ct);

    // ============================================================
    // Site Implementations
    // ============================================================

    public async Task<PagedResult<SiteDetailDto>> GetSitesPagedAsync(SiteQueryFilter filter, CancellationToken ct = default)
    {
        var q = db.Sites.AsNoTracking()
            .Include(x => x.Client)
            .Include(x => x.Locations)
            .Include(x => x.UserSites)
            .AsSplitQuery()
            .AsQueryable();

        if (filter.ClientId.HasValue)
        {
            q = q.Where(x => x.Client.Id == filter.ClientId.Value);
        }

        if (!string.IsNullOrWhiteSpace(filter.Status))
        {
            q = q.Where(x => x.Status == filter.Status);
        }

        if (!string.IsNullOrWhiteSpace(filter.Region))
        {
            q = q.Where(x => x.Region == filter.Region);
        }

        if (!string.IsNullOrWhiteSpace(filter.Country))
        {
            q = q.Where(x => x.Country == filter.Country);
        }

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var s = filter.Search.Trim().ToLower();
            q = q.Where(x => x.Name.ToLower().Contains(s)
                || x.Code.ToLower().Contains(s)
                || (x.City != null && x.City.ToLower().Contains(s))
                || (x.Client.Name != null && x.Client.Name.ToLower().Contains(s)));
        }

        if (filter.From.HasValue) q = q.Where(x => x.CreatedAt >= filter.From.Value);
        if (filter.To.HasValue) q = q.Where(x => x.CreatedAt < filter.To.Value);

        var total = await q.CountAsync(ct);

        q = filter.Sort?.ToLower() switch
        {
            "name_desc" => q.OrderByDescending(x => x.Name),
            "code_asc" => q.OrderBy(x => x.Code),
            "createdat_desc" => q.OrderByDescending(x => x.CreatedAt),
            _ => q.OrderBy(x => x.Client.Name).ThenBy(x => x.Name)
        };

        var page = filter.Page < 1 ? 1 : filter.Page;
        var pageSize = Math.Clamp(filter.PageSize < 1 ? 10 : filter.PageSize, 1, 500);

        var sites = await q.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        var items = sites.Select(ToSiteDetailDto).ToList();

        return new PagedResult<SiteDetailDto>(items, total);
    }

    public async Task<SiteSummaryCountsDto> GetSitesSummaryAsync(DateTimeOffset? from, DateTimeOffset? to, Guid? clientId = null, CancellationToken ct = default)
    {
        var f = from ?? DateTimeOffset.UtcNow.AddDays(-30);
        var t = to ?? DateTimeOffset.UtcNow;

        var q = db.Sites.AsNoTracking();
        if (clientId.HasValue) q = q.Where(x => x.Client.Id == clientId.Value);

        var siteStats = await q.GroupBy(_ => 1)
            .Select(g => new
            {
                Total = g.Count(),
                TotalChange = g.Count(x => x.CreatedAt >= f && x.CreatedAt < t),
                Active = g.Count(x => x.Status == "Active" || (x.Status == null && x.IsActive)),
                ActiveChange = g.Count(x => (x.Status == "Active" || (x.Status == null && x.IsActive)) && x.CreatedAt >= f && x.CreatedAt < t),
                Inactive = g.Count(x => x.Status == "Inactive" || (x.Status == null && !x.IsActive)),
                InactiveChange = g.Count(x => (x.Status == "Inactive" || (x.Status == null && !x.IsActive)) && x.CreatedAt >= f && x.CreatedAt < t)
            })
            .FirstOrDefaultAsync(ct);

        var locQuery = db.SiteLocations.AsNoTracking();
        if (clientId.HasValue) locQuery = locQuery.Where(x => x.Site.Client.Id == clientId.Value);
        var locStats = await locQuery.GroupBy(_ => 1)
            .Select(g => new
            {
                Total = g.Count(),
                Change = g.Count(x => x.CreatedAt >= f && x.CreatedAt < t)
            })
            .FirstOrDefaultAsync(ct);

        return new SiteSummaryCountsDto(
            new SiteSummaryCountItemDto(siteStats?.Total ?? 0, siteStats?.TotalChange ?? 0),
            new SiteSummaryCountItemDto(siteStats?.Active ?? 0, siteStats?.ActiveChange ?? 0),
            new SiteSummaryCountItemDto(siteStats?.Inactive ?? 0, siteStats?.InactiveChange ?? 0),
            new SiteSummaryCountItemDto(locStats?.Total ?? 0, locStats?.Change ?? 0));
    }

    public async Task<SiteDetailDto?> GetSiteDetailAsync(Guid id, CancellationToken ct = default)
    {
        var site = await db.Sites.AsNoTracking()
            .Include(x => x.Client)
            .Include(x => x.Locations)
            .Include(x => x.UserSites)
            .AsSplitQuery()
            .FirstOrDefaultAsync(x => x.Id == id, ct);

        return site is null ? null : ToSiteDetailDto(site);
    }

    public async Task<IReadOnlyList<SiteLocationDto>> GetSiteLocationsAsync(Guid siteId, CancellationToken ct = default)
    {
        var locations = await db.SiteLocations.AsNoTracking()
            .Where(x => x.Site.Id == siteId)
            .OrderBy(x => x.Name)
            .ToListAsync(ct);

        return locations.Select(x => new SiteLocationDto(x.Id, siteId, x.Name, x.Code, x.Type, x.Status, x.CreatedAt, x.UpdatedAt)).ToList();
    }

    public Task<SiteLocation?> GetSiteLocationAsync(Guid siteId, Guid locId, CancellationToken ct = default)
        => db.SiteLocations.Include(x => x.Site).FirstOrDefaultAsync(x => x.Site.Id == siteId && x.Id == locId, ct);

    public void AddSiteLocation(SiteLocation location) => db.SiteLocations.Add(location);

    public async Task<IReadOnlyList<SiteAssignedUserDto>> GetSiteAssignedUsersAsync(Guid siteId, CancellationToken ct = default)
    {
        var users = await db.UserSites.AsNoTracking()
            .Include(x => x.User)
            .Include(x => x.Role)
            .Where(x => x.Site.Id == siteId && x.IsActive)
            .OrderBy(x => x.User.UserName)
            .ToListAsync(ct);

        return users.Select(x => new SiteAssignedUserDto(
            x.User.Id,
            x.User.UserName,
            $"{x.User.FirstName} {x.User.LastName}".Trim(),
            x.User.Email,
            x.Role.Name)).ToList();
    }

    public async Task RemoveSiteUserAssignmentAsync(Guid siteId, Guid userId, CancellationToken ct = default)
    {
        await db.UserSites.Where(x => x.Site.Id == siteId && x.User.Id == userId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.IsActive, false).SetProperty(x => x.UpdatedAt, DateTimeOffset.UtcNow), ct);
    }

    // ============================================================
    // User Implementations
    // ============================================================

    public async Task<PagedResult<UserListItemDto>> GetUsersPagedAsync(UserQueryFilter filter, CancellationToken ct = default)
    {
        var q = db.Users.AsNoTracking()
            .Include(x => x.ClientRoles).ThenInclude(x => x.Role)
            .Include(x => x.ClientRoles).ThenInclude(x => x.Client)
            .Include(x => x.UserSites).ThenInclude(x => x.Role)
            .Include(x => x.UserSites).ThenInclude(x => x.Site)
            .AsSplitQuery()
            .AsQueryable();

        if (filter.ClientId.HasValue)
        {
            q = q.Where(x => x.ClientRoles.Any(cr => cr.Client.Id == filter.ClientId.Value && cr.IsActive)
                || x.UserSites.Any(us => us.Site.Client.Id == filter.ClientId.Value && us.IsActive));
        }

        if (filter.SiteId.HasValue)
        {
            q = q.Where(x => x.UserSites.Any(us => us.Site.Id == filter.SiteId.Value && us.IsActive));
        }

        if (!string.IsNullOrWhiteSpace(filter.Status))
        {
            q = q.Where(x => x.Status == filter.Status);
        }

        if (filter.RoleId.HasValue)
        {
            q = q.Where(x => x.ClientRoles.Any(cr => cr.RoleId == filter.RoleId.Value && cr.IsActive)
                || x.UserSites.Any(us => us.RoleId == filter.RoleId.Value && us.IsActive));
        }

        if (!string.IsNullOrWhiteSpace(filter.Role))
        {
            q = q.Where(x => x.ClientRoles.Any(cr => cr.Role.Name == filter.Role && cr.IsActive)
                || x.UserSites.Any(us => us.Role.Name == filter.Role && us.IsActive)
                || (filter.Role == SystemRoles.SystemAdmin && x.IsSystemAdmin));
        }

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var s = filter.Search.Trim().ToLower();
            q = q.Where(x => x.UserName.ToLower().Contains(s)
                || x.FirstName.ToLower().Contains(s)
                || x.LastName.ToLower().Contains(s)
                || (x.Email != null && x.Email.ToLower().Contains(s))
                || (x.MobileNumber != null && x.MobileNumber.ToLower().Contains(s)));
        }

        if (filter.From.HasValue) q = q.Where(x => x.CreatedAt >= filter.From.Value);
        if (filter.To.HasValue) q = q.Where(x => x.CreatedAt < filter.To.Value);

        var total = await q.CountAsync(ct);

        q = filter.Sort?.ToLower() switch
        {
            "username_desc" => q.OrderByDescending(x => x.UserName),
            "firstname_asc" => q.OrderBy(x => x.FirstName),
            "createdat_desc" => q.OrderByDescending(x => x.CreatedAt),
            _ => q.OrderBy(x => x.UserName)
        };

        var page = filter.Page < 1 ? 1 : filter.Page;
        var pageSize = Math.Clamp(filter.PageSize < 1 ? 10 : filter.PageSize, 1, 500);

        var users = await q.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        var items = users.Select(ToUserListItemDto).ToList();

        return new PagedResult<UserListItemDto>(items, total);
    }

    public async Task<UserSummaryCountsDto> GetUsersSummaryAsync(DateTimeOffset? from, DateTimeOffset? to, Guid? clientId = null, CancellationToken ct = default)
    {
        var f = from ?? DateTimeOffset.UtcNow.AddDays(-30);
        var t = to ?? DateTimeOffset.UtcNow;
        var now = DateTimeOffset.UtcNow;

        var q = db.Users.AsNoTracking();
        if (clientId.HasValue)
        {
            q = q.Where(x => x.ClientRoles.Any(cr => cr.Client.Id == clientId.Value && cr.IsActive)
                || x.UserSites.Any(us => us.Site.Client.Id == clientId.Value && us.IsActive));
        }

        var stats = await q.GroupBy(_ => 1)
            .Select(g => new
            {
                Total = g.Count(),
                TotalChange = g.Count(x => x.CreatedAt >= f && x.CreatedAt < t),
                Active = g.Count(x => x.Status == "Active" || (x.Status == null && x.IsActive)),
                ActiveChange = g.Count(x => (x.Status == "Active" || (x.Status == null && x.IsActive)) && x.CreatedAt >= f && x.CreatedAt < t),
                Inactive = g.Count(x => x.Status == "Inactive" || (x.Status == null && !x.IsActive)),
                InactiveChange = g.Count(x => (x.Status == "Inactive" || (x.Status == null && !x.IsActive)) && x.CreatedAt >= f && x.CreatedAt < t),
                Locked = g.Count(x => x.Status == "Locked" || (x.LockoutEnd != null && x.LockoutEnd > now)),
                LockedChange = g.Count(x => (x.Status == "Locked" || (x.LockoutEnd != null && x.LockoutEnd > now)) && x.CreatedAt >= f && x.CreatedAt < t)
            })
            .FirstOrDefaultAsync(ct);

        return stats is null
            ? new UserSummaryCountsDto(
                new UserSummaryCountItemDto(0, 0),
                new UserSummaryCountItemDto(0, 0),
                new UserSummaryCountItemDto(0, 0),
                new UserSummaryCountItemDto(0, 0))
            : new UserSummaryCountsDto(
                new UserSummaryCountItemDto(stats.Total, stats.TotalChange),
                new UserSummaryCountItemDto(stats.Active, stats.ActiveChange),
                new UserSummaryCountItemDto(stats.Inactive, stats.InactiveChange),
                new UserSummaryCountItemDto(stats.Locked, stats.LockedChange));
    }

    public async Task<UserDetailDto?> GetUserDetailAsync(Guid id, CancellationToken ct = default)
    {
        var user = await db.Users.AsNoTracking()
            .Include(x => x.ClientRoles).ThenInclude(x => x.Role)
            .Include(x => x.ClientRoles).ThenInclude(x => x.Client)
            .Include(x => x.UserSites).ThenInclude(x => x.Role)
            .Include(x => x.UserSites).ThenInclude(x => x.Site)
            .AsSplitQuery()
            .FirstOrDefaultAsync(x => x.Id == id, ct);

        if (user is null) return null;

        var clientRole = user.ClientRoles.FirstOrDefault(x => x.IsActive);
        var primaryClient = clientRole?.Client;
        var primaryRoleId = clientRole?.RoleId;
        var primaryRoleName = clientRole?.Role.Name ?? (user.IsSystemAdmin ? SystemRoles.SystemAdmin : null);

        var assignedSites = user.UserSites.Where(x => x.IsActive).Select(x => new UserAssignedSiteDto(x.Site.Id, x.Site.Name, x.Role.Name)).ToList();

        return new UserDetailDto(
            user.Id,
            user.UserName,
            $"{user.FirstName} {user.LastName}".Trim(),
            user.FirstName,
            user.LastName,
            user.Email,
            user.MobileNumber,
            user.Designation,
            user.Status,
            user.IsActive,
            user.IsSystemAdmin,
            primaryClient?.Id,
            primaryClient?.Name,
            primaryRoleId,
            primaryRoleName,
            assignedSites,
            user.LastLoginAt,
            user.TwoFactorEnabled,
            user.FailedLoginCount,
            user.LockoutEnd,
            user.InvitationTokenHash,
            user.InvitationExpiry,
            user.InvitedBy,
            user.InvitationStatus,
            user.CreatedAt,
            user.UpdatedAt);
    }

    public async Task<IReadOnlyList<RecentActivityDto>> GetUserActivityAsync(Guid userId, int limit = 20, CancellationToken ct = default)
    {
        var strId = userId.ToString();
        var logs = await db.AuditLogs.AsNoTracking()
            .Where(x => x.ActorUserId == userId || x.EntityId == strId)
            .OrderByDescending(x => x.Timestamp)
            .Take(limit)
            .Select(x => new { x.Id, x.EntityType, x.Action, x.Detail, x.Timestamp })
            .ToListAsync(ct);

        return logs.Select(x => new RecentActivityDto(
            x.Id,
            x.EntityType,
            $"{x.EntityType} {x.Action}",
            x.Detail ?? $"{x.Action} on {x.EntityType}",
            x.Timestamp,
            ResolveIconKey(x.EntityType, x.Action))).ToList();
    }

    public async Task<int> BulkUpdateUserStatusAsync(IEnumerable<Guid> userIds, bool active, string status, CancellationToken ct = default)
    {
        var idList = userIds.ToList();
        return await db.Users
            .Where(x => idList.Contains(x.Id) && !x.IsSystemAdmin) // never bulk deactivate system admin
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.IsActive, active)
                .SetProperty(x => x.Status, status)
                .SetProperty(x => x.UpdatedAt, DateTimeOffset.UtcNow), ct);
    }

    public Task UnlockUserAsync(Guid id, CancellationToken ct = default)
        => db.Users.Where(x => x.Id == id)
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.LockoutEnd, (DateTimeOffset?)null)
                .SetProperty(x => x.FailedLoginCount, 0)
                .SetProperty(x => x.Status, "Active")
                .SetProperty(x => x.IsActive, true)
                .SetProperty(x => x.UpdatedAt, DateTimeOffset.UtcNow), ct);

    public Task<int> GetActiveSuperAdminCountAsync(CancellationToken ct = default)
        => db.Users.CountAsync(x => x.IsSystemAdmin && x.IsActive, ct);

    // ============================================================
    // Helpers
    // ============================================================

    private static ClientDetailDto ToClientDetailDto(Client c, int userCount)
    {
        var sites = c.Sites.Select(s => new ClientSiteSummaryDto(
            s.Id,
            s.Name,
            s.Code,
            s.Status ?? (s.IsActive ? "Active" : "Inactive"),
            s.City,
            s.State,
            s.IsActive)).ToList();

        return new ClientDetailDto(
            c.Id,
            c.Name,
            c.Code ?? "",
            c.Domain,
            c.LogoKey,
            c.LogoKey != null ? $"/api/clients/{c.Id}/logo" : null,
            c.ContactName,
            c.ContactEmail,
            c.ContactPhone,
            c.PlanId,
            c.SubscriptionStart,
            c.SubscriptionEnd,
            c.Status ?? (c.IsActive ? "Active" : "Inactive"),
            c.Sites.Count,
            userCount,
            c.IsActive,
            c.CreatedAt,
            c.UpdatedAt,
            sites);
    }

    private static SiteDetailDto ToSiteDetailDto(Site s)
    {
        var locs = s.Locations.Select(l => new SiteLocationDto(
            l.Id,
            s.Id,
            l.Name,
            l.Code,
            l.Type,
            l.Status,
            l.CreatedAt,
            l.UpdatedAt)).ToList();

        var areas = s.Locations.Count(x => x.Type == "Area" || x.Type == "Yard Block");
        var yardBlocks = s.Locations.Count(x => x.Type == "Yard Block");
        var gates = s.Locations.Count(x => x.Type == "Gate");
        var equipment = s.Locations.Count(x => x.Type == "Equipment" || x.Type == "Warehouse");

        return new SiteDetailDto(
            s.Id,
            s.Client.Id,
            s.Client.Name,
            s.Name,
            s.Code,
            s.Type,
            s.Address,
            s.City,
            s.State,
            s.Region,
            s.Country,
            s.Latitude,
            s.Longitude,
            s.ContactEmail,
            s.ContactPhone,
            s.Status ?? (s.IsActive ? "Active" : "Inactive"),
            s.TimeZone,
            s.OperatingHours,
            s.DateFormat,
            s.DefaultContainerCapacity,
            s.GateOperationEnabled,
            s.NotificationsEnabled,
            s.IsActive,
            s.Locations.Count,
            s.UserSites.Count(x => x.IsActive),
            new SiteDrawerCountsDto(areas, yardBlocks, gates, equipment),
            s.CreatedAt,
            s.UpdatedAt,
            locs,
            s.AutoTask,
            s.AutoTaskUpdatedBy,
            s.AutoTaskUpdatedTime);
    }

    private static UserListItemDto ToUserListItemDto(User u)
    {
        var primaryClientRole = u.ClientRoles.FirstOrDefault(x => x.IsActive);
        var primaryClient = primaryClientRole?.Client;
        var primaryRoleId = primaryClientRole?.RoleId;
        var primaryRoleName = primaryClientRole?.Role.Name ?? (u.IsSystemAdmin ? SystemRoles.SystemAdmin : null);

        var sites = u.UserSites.Where(x => x.IsActive).Select(x => new UserAssignedSiteDto(x.Site.Id, x.Site.Name, x.Role.Name)).ToList();

        return new UserListItemDto(
            u.Id,
            u.UserName,
            $"{u.FirstName} {u.LastName}".Trim(),
            u.FirstName,
            u.LastName,
            u.Email,
            u.MobileNumber,
            u.Designation,
            u.Status ?? (u.IsActive ? "Active" : "Inactive"),
            u.IsActive,
            u.IsSystemAdmin,
            primaryClient?.Id,
            primaryClient?.Name,
            primaryRoleId,
            primaryRoleName,
            sites,
            u.LastLoginAt,
            u.TwoFactorEnabled,
            u.CreatedAt,
            u.UpdatedAt);
    }

    private static string ResolveIconKey(string entityType, string action) => entityType.ToLowerInvariant() switch
    {
        "user" => action.ToLowerInvariant().Contains("login") ? "log-in" : "user",
        "client" => "building",
        "site" => "map-pin",
        "auth" => "key",
        _ => "activity"
    };

    private static IQueryable<T> Q<T>(DbSet<T> set, bool tracking) where T : class => tracking ? set : set.AsNoTracking();
}
