using System.Security.Claims;
using Ardalis.Result;
using CFS.Admin.Infrastructure.Security;
using CFS.Admin.Application.Abstractions;
using CFS.Admin.Application.Clients;
using CFS.Admin.Application.Common;
using CFS.Admin.Application.Dashboard;
using CFS.Admin.Application.Permissions;
using CFS.Admin.Application.Roles;
using CFS.Admin.Application.Sites;
using CFS.Admin.Application.Users;
using CFS.Admin.Domain;
using CFS.Admin.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using Xunit;

namespace CFS.Admin.Tests;

public sealed class RolesAndPermissionsTests
{
    private sealed class TestCurrentUser : ICurrentUser
    {
        public bool IsAuthenticated { get; set; } = true;
        public Guid UserId { get; set; } = Guid.NewGuid();
        public string? UserName { get; set; } = "testuser";
        public Guid? ClientId { get; set; } = Guid.NewGuid();
        public Guid? SiteId { get; set; } = Guid.NewGuid();
        public List<string> RolesList { get; set; } = [SystemRoles.SystemAdmin];
        public List<string> PermsList { get; set; } = [];

        public IReadOnlyCollection<string> Roles => RolesList;
        public IReadOnlyCollection<string> Permissions => PermsList;
        public IReadOnlyCollection<Guid> AssignedClientIds => ClientId.HasValue ? [ClientId.Value] : [];
        public IReadOnlyCollection<Guid> AssignedSiteIds => SiteId.HasValue ? [SiteId.Value] : [];

        public bool IsInRole(string role) => RolesList.Contains(role, StringComparer.OrdinalIgnoreCase);
        public bool HasPermission(string permission) => PermsList.Contains(permission, StringComparer.Ordinal);
        public bool HasClientRole(Guid clientId, string role) => true;
        public bool HasSiteRole(Guid siteId, string role) => true;
    }

    private sealed class FakeAuditService : IAuditService
    {
        public List<AuditEntry> WrittenEntries { get; } = [];
        public Task WriteAsync(AuditEntry entry, CancellationToken ct = default)
        {
            WrittenEntries.Add(entry);
            return Task.CompletedTask;
        }
    }

    private sealed class InMemoryRoleAdminRepository : IAdminRepository
    {
        public List<Role> Roles { get; } =
        [
            new Role { Id = 1, Name = SystemRoles.SystemAdmin, DisplayName = "System Administrator", Scope = RoleScope.System, IsSystem = true, FullAccess = true },
            new Role { Id = 2, Name = SystemRoles.ClientAdmin, DisplayName = "Client Administrator", Scope = RoleScope.Client, IsSystem = true, FullAccess = false },
            new Role { Id = 3, Name = SystemRoles.SiteAdmin, DisplayName = "Site Administrator", Scope = RoleScope.Site, IsSystem = true, FullAccess = false },
            new Role { Id = 4, Name = SystemRoles.User, DisplayName = "User", Scope = RoleScope.Site, IsSystem = true, FullAccess = false },
            new Role { Id = 5, Name = SystemRoles.GateOperator, DisplayName = "Gate Operator", Scope = RoleScope.Site, IsSystem = true, FullAccess = false }
        ];

        public List<Permission> Permissions { get; } =
        [
            new Permission { Id = 1, Code = "tasks.view", Label = "View Tasks", GroupCode = "tasks", GroupName = "Tasks", Icon = "task_alt", Portal = "Site", DisplayOrder = 10 },
            new Permission { Id = 2, Code = "tasks.manage", Label = "Manage Tasks", GroupCode = "tasks", GroupName = "Tasks", Icon = "task_alt", Portal = "Site", DisplayOrder = 20 },
            new Permission { Id = 3, Code = "gate-events.view", Label = "View Gate Events", GroupCode = "gate-events", GroupName = "Gate Events", Icon = "door_front", Portal = "Site", DisplayOrder = 30 },
            new Permission { Id = 4, Code = "admin.roles.view", Label = "View Roles", GroupCode = "admin.roles", GroupName = "Client Roles", Icon = "manage_accounts", Portal = "Admin", DisplayOrder = 40 }
        ];

        public Dictionary<int, List<string>> RolePermissionsMap { get; } = new()
        {
            [3] = ["tasks.view", "tasks.manage"],
            [5] = ["tasks.view", "gate-events.view"]
        };

        public Dictionary<int, int> UserCounts { get; } = new()
        {
            [1] = 1,
            [2] = 2,
            [3] = 4,
            [4] = 10,
            [5] = 3
        };

        public int BumpTokenVersionCallCount { get; private set; }

        public Task<Role?> GetRoleAsync(string name, RoleScope scope, CancellationToken ct = default)
            => Task.FromResult(Roles.FirstOrDefault(x => x.Name == name && x.Scope == scope));

        public Task<IReadOnlyList<Role>> GetRolesAsync(CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<Role>>(Roles);

        public Task<Role?> GetRoleByIdAsync(int id, bool includePermissions = false, CancellationToken ct = default)
        {
            var role = Roles.FirstOrDefault(x => x.Id == id);
            if (role != null && includePermissions && RolePermissionsMap.TryGetValue(id, out var codes))
            {
                role.RolePermissions = codes.Select(c => new RolePermission
                {
                    RoleId = id,
                    Role = role,
                    Permission = Permissions.First(p => p.Code == c),
                    PermissionId = Permissions.First(p => p.Code == c).Id
                }).ToList();
            }
            return Task.FromResult(role);
        }

        public Task<IReadOnlyList<RoleDto>> GetDetailedRolesAsync(CancellationToken ct = default)
        {
            var list = Roles.Select(r =>
            {
                var perms = r.FullAccess ? Permissions.Select(p => p.Code).ToList() : (RolePermissionsMap.TryGetValue(r.Id, out var pList) ? pList : []);
                var count = UserCounts.TryGetValue(r.Id, out var c) ? c : 0;
                return new RoleDto(r.Id, r.Name, r.DisplayName, r.Scope.ToString(), r.Description, r.IsSystem, r.FullAccess, count, perms);
            }).ToList();
            return Task.FromResult<IReadOnlyList<RoleDto>>(list);
        }

        public Task<RoleDto?> GetDetailedRoleAsync(int id, CancellationToken ct = default)
        {
            var r = Roles.FirstOrDefault(x => x.Id == id);
            if (r == null) return Task.FromResult<RoleDto?>(null);
            var perms = r.FullAccess ? Permissions.Select(p => p.Code).ToList() : (RolePermissionsMap.TryGetValue(r.Id, out var pList) ? pList : []);
            var count = UserCounts.TryGetValue(r.Id, out var c) ? c : 0;
            return Task.FromResult<RoleDto?>(new RoleDto(r.Id, r.Name, r.DisplayName, r.Scope.ToString(), r.Description, r.IsSystem, r.FullAccess, count, perms));
        }

        public Task<bool> RoleDisplayNameExistsAsync(string displayName, RoleScope scope, int? exceptRoleId = null, CancellationToken ct = default)
            => Task.FromResult(Roles.Any(x => x.Scope == scope && string.Equals(x.DisplayName, displayName, StringComparison.OrdinalIgnoreCase) && (!exceptRoleId.HasValue || x.Id != exceptRoleId.Value)));

        public Task<int> GetRoleAssignedUserCountAsync(int roleId, CancellationToken ct = default)
            => Task.FromResult(UserCounts.TryGetValue(roleId, out var c) ? c : 0);

        public void AddRole(Role role)
        {
            role.Id = Roles.Max(x => x.Id) + 1;
            Roles.Add(role);
            if (role.RolePermissions.Count > 0)
            {
                RolePermissionsMap[role.Id] = role.RolePermissions.Select(rp => Permissions.First(p => p.Id == rp.PermissionId).Code).ToList();
            }
        }

        public void DeleteRole(Role role)
        {
            Roles.Remove(role);
            RolePermissionsMap.Remove(role.Id);
            UserCounts.Remove(role.Id);
        }

        public Task<IReadOnlyList<Permission>> GetPermissionsAsync(string? portal = null, CancellationToken ct = default)
        {
            IEnumerable<Permission> list = Permissions;
            if (!string.IsNullOrWhiteSpace(portal))
                list = list.Where(p => string.Equals(p.Portal, portal, StringComparison.OrdinalIgnoreCase));
            return Task.FromResult<IReadOnlyList<Permission>>(list.OrderBy(p => p.DisplayOrder).ToList());
        }

        public Task<IReadOnlyList<string>> ValidatePermissionCodesAsync(IEnumerable<string> codes, CancellationToken ct = default)
        {
            var valid = new HashSet<string>(Permissions.Select(p => p.Code), StringComparer.OrdinalIgnoreCase);
            var unknown = codes.Where(c => !valid.Contains(c)).ToList();
            return Task.FromResult<IReadOnlyList<string>>(unknown);
        }

        public Task UpdateRolePermissionsAsync(int roleId, IEnumerable<string> permissionCodes, CancellationToken ct = default)
        {
            RolePermissionsMap[roleId] = permissionCodes.ToList();
            return Task.CompletedTask;
        }

        public Task<int> BumpTokenVersionForRoleUsersAsync(int roleId, CancellationToken ct = default)
        {
            BumpTokenVersionCallCount++;
            return Task.FromResult(UserCounts.TryGetValue(roleId, out var c) ? c : 0);
        }

        public Task<IReadOnlyList<string>> GetUserEffectivePermissionsAsync(long userDatabaseId, bool isSystemAdmin, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<string>>(Permissions.Select(p => p.Code).ToList());

        // Stubs for remaining interface methods
        public Task<Client?> GetClientAsync(Guid id, bool tracking = true, CancellationToken ct = default) => Task.FromResult<Client?>(null);
        public Task<IReadOnlyList<Client>> GetAllClientsAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Client>>([]);
        public Task<IReadOnlyList<Client>> GetAccessibleClientsAsync(long userDatabaseId, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Client>>([]);
        public void AddClient(Client client) { }
        public Task DeactivateSitesForClientAsync(long clientDatabaseId, CancellationToken ct = default) => Task.CompletedTask;
        public Task<Site?> GetSiteAsync(Guid id, bool includeClient = false, bool tracking = true, CancellationToken ct = default) => Task.FromResult<Site?>(null);
        public Task<IReadOnlyList<Site>> GetSitesByClientAsync(long clientDatabaseId, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Site>>([]);
        public Task<IReadOnlyList<Site>> GetAccessibleSitesAsync(long userDatabaseId, bool isSystemAdmin, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Site>>([]);
        public Task<bool> SiteCodeExistsAsync(long clientDatabaseId, string code, Guid? exceptSiteId = null, CancellationToken ct = default) => Task.FromResult(false);
        public void AddSite(Site site) { }
        public Task<User?> GetUserAsync(Guid id, UserLoad load = UserLoad.Basic, bool tracking = true, CancellationToken ct = default) => Task.FromResult<User?>(null);
        public Task<User?> GetUserByNormalizedLoginAsync(string normalized, CancellationToken ct = default) => Task.FromResult<User?>(null);
        public Task<IReadOnlyList<User>> GetUsersByClientAsync(long clientDatabaseId, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<User>>([]);
        public Task<IReadOnlyList<User>> GetUsersBySiteAsync(long siteDatabaseId, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<User>>([]);
        public Task<bool> UserNameExistsAsync(string normalizedUserName, Guid? exceptUserId = null, CancellationToken ct = default) => Task.FromResult(false);
        public Task<bool> EmailExistsAsync(string normalizedEmail, Guid? exceptUserId = null, CancellationToken ct = default) => Task.FromResult(false);
        public void AddUser(User user) { }
        public Task<bool> HasClientRoleAsync(long userDatabaseId, long clientDatabaseId, string role, CancellationToken ct = default) => Task.FromResult(false);
        public Task<IReadOnlyList<string>> GetSiteRoleNamesAsync(long userDatabaseId, long siteDatabaseId, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<string>>([]);
        public Task<UserAccessSnapshot> GetUserAccessSnapshotAsync(long userDatabaseId, bool isSystemAdmin, CancellationToken ct = default) => Task.FromResult<UserAccessSnapshot>(null!);
        public Task<UserClientRole?> GetClientRoleAssignmentAsync(long userDatabaseId, long clientDatabaseId, int roleId, bool activeOnly = false, CancellationToken ct = default) => Task.FromResult<UserClientRole?>(null);
        public Task<UserSite?> GetSiteRoleAssignmentAsync(long userDatabaseId, long siteDatabaseId, int roleId, bool activeOnly = false, CancellationToken ct = default) => Task.FromResult<UserSite?>(null);
        public void AddClientRole(UserClientRole assignment) { }
        public void AddSiteRole(UserSite assignment) { }
        public Task<RefreshToken?> GetRefreshTokenByHashAsync(string hash, CancellationToken ct = default) => Task.FromResult<RefreshToken?>(null);
        public void AddRefreshToken(RefreshToken token) { }
        public Task RevokeRefreshFamilyAsync(Guid familyId, string? ip, CancellationToken ct = default) => Task.CompletedTask;
        public Task RevokeRefreshTokensForUserAsync(long userDatabaseId, string? ip, CancellationToken ct = default) => Task.CompletedTask;
        public Task<PasswordResetToken?> GetPasswordResetTokenByHashAsync(string hash, CancellationToken ct = default) => Task.FromResult<PasswordResetToken?>(null);
        public Task InvalidatePasswordResetTokensAsync(long userDatabaseId, CancellationToken ct = default) => Task.CompletedTask;
        public void AddPasswordResetToken(PasswordResetToken token) { }
        public Task<DashboardSummaryDto> GetDashboardSummaryAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken ct = default) => Task.FromResult<DashboardSummaryDto>(null!);
        public Task<IReadOnlyList<TenantGrowthPointDto>> GetTenantGrowthAsync(int months, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<TenantGrowthPointDto>>([]);
        public Task<IReadOnlyList<ActiveUsersTrendPointDto>> GetActiveUsersTrendAsync(int months, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<ActiveUsersTrendPointDto>>([]);
        public Task<SitesByStatusDto> GetSitesByStatusAsync(CancellationToken ct = default) => Task.FromResult<SitesByStatusDto>(null!);
        public Task<IReadOnlyList<RecentActivityDto>> GetRecentActivityAsync(int limit, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<RecentActivityDto>>([]);
        public Task<NotificationListDto> GetNotificationsAsync(Guid? userId, CancellationToken ct = default) => Task.FromResult<NotificationListDto>(null!);
        public Task<bool> MarkNotificationReadAsync(Guid id, Guid? userId, CancellationToken ct = default) => Task.FromResult(true);
        public Task MarkAllNotificationsReadAsync(Guid? userId, CancellationToken ct = default) => Task.CompletedTask;
        public Task<CFS.Admin.Application.Common.PagedResult<ClientDetailDto>> GetClientsPagedAsync(ClientQueryFilter filter, CancellationToken ct = default) => Task.FromResult<CFS.Admin.Application.Common.PagedResult<ClientDetailDto>>(null!);
        public Task<ClientSummaryCountsDto> GetClientsSummaryAsync(DateTimeOffset? from, DateTimeOffset? to, CancellationToken ct = default) => Task.FromResult<ClientSummaryCountsDto>(null!);
        public Task<ClientDetailDto?> GetClientDetailAsync(Guid id, CancellationToken ct = default) => Task.FromResult<ClientDetailDto?>(null);
        public Task<bool> ClientCodeExistsAsync(string code, Guid? exceptClientId = null, CancellationToken ct = default) => Task.FromResult(false);
        public Task<bool> ClientNameExistsAsync(string name, Guid? exceptClientId = null, CancellationToken ct = default) => Task.FromResult(false);
        public Task UpdateClientLogoAsync(Guid id, string? logoKey, CancellationToken ct = default) => Task.CompletedTask;
        public Task UpdateClientStatusAsync(Guid id, string status, CancellationToken ct = default) => Task.CompletedTask;
        public Task<CFS.Admin.Application.Common.PagedResult<SiteDetailDto>> GetSitesPagedAsync(SiteQueryFilter filter, CancellationToken ct = default) => Task.FromResult<CFS.Admin.Application.Common.PagedResult<SiteDetailDto>>(null!);
        public Task<SiteSummaryCountsDto> GetSitesSummaryAsync(DateTimeOffset? from, DateTimeOffset? to, Guid? clientId = null, CancellationToken ct = default) => Task.FromResult<SiteSummaryCountsDto>(null!);
        public Task<SiteDetailDto?> GetSiteDetailAsync(Guid id, CancellationToken ct = default) => Task.FromResult<SiteDetailDto?>(null);
        public Task<IReadOnlyList<SiteLocationDto>> GetSiteLocationsAsync(Guid siteId, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<SiteLocationDto>>([]);
        public Task<SiteLocation?> GetSiteLocationAsync(Guid siteId, Guid locId, CancellationToken ct = default) => Task.FromResult<SiteLocation?>(null);
        public void AddSiteLocation(SiteLocation location) { }
        public Task<IReadOnlyList<SiteAssignedUserDto>> GetSiteAssignedUsersAsync(Guid siteId, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<SiteAssignedUserDto>>([]);
        public Task RemoveSiteUserAssignmentAsync(Guid siteId, Guid userId, CancellationToken ct = default) => Task.CompletedTask;
        public Task<CFS.Admin.Application.Common.PagedResult<UserListItemDto>> GetUsersPagedAsync(UserQueryFilter filter, CancellationToken ct = default) => Task.FromResult<CFS.Admin.Application.Common.PagedResult<UserListItemDto>>(null!);
        public Task<UserSummaryCountsDto> GetUsersSummaryAsync(DateTimeOffset? from, DateTimeOffset? to, Guid? clientId = null, CancellationToken ct = default) => Task.FromResult<UserSummaryCountsDto>(null!);
        public Task<UserDetailDto?> GetUserDetailAsync(Guid id, CancellationToken ct = default) => Task.FromResult<UserDetailDto?>(null);
        public Task<IReadOnlyList<RecentActivityDto>> GetUserActivityAsync(Guid userId, int limit = 20, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<RecentActivityDto>>([]);
        public Task<int> BulkUpdateUserStatusAsync(IEnumerable<Guid> userIds, bool active, string status, CancellationToken ct = default) => Task.FromResult(0);
        public Task UnlockUserAsync(Guid id, CancellationToken ct = default) => Task.CompletedTask;
        public Task<int> GetActiveSuperAdminCountAsync(CancellationToken ct = default) => Task.FromResult(1);
    }

    [Fact]
    public async Task GetPermissions_ReturnsGroupedPermissions_FilterableByPortal()
    {
        var repo = new InMemoryRoleAdminRepository();
        var user = new TestCurrentUser { RolesList = [SystemRoles.SystemAdmin] };
        var handler = new GetPermissionsHandler(repo, user);

        var allResult = await handler.Handle(new GetPermissionsQuery(), CancellationToken.None);
        Assert.True(allResult.IsSuccess);
        Assert.Equal(3, allResult.Value.Count); // tasks, gate-events, admin.roles

        var siteResult = await handler.Handle(new GetPermissionsQuery("Site"), CancellationToken.None);
        Assert.True(siteResult.IsSuccess);
        Assert.All(siteResult.Value, g => Assert.Equal("Site", g.Portal));
        Assert.Equal(2, siteResult.Value.Count);
    }

    [Fact]
    public async Task GetRoles_ScopeVisibility_IsEnforced()
    {
        var repo = new InMemoryRoleAdminRepository();

        // SystemAdmin sees all
        var sysUser = new TestCurrentUser { RolesList = [SystemRoles.SystemAdmin] };
        var sysHandler = new GetRolesHandler(repo, sysUser);
        var sysResult = await sysHandler.Handle(new GetRolesQuery(), CancellationToken.None);
        Assert.Equal(5, sysResult.Value.Count);

        // ClientAdmin does not see SystemAdmin / System scope
        var clientUser = new TestCurrentUser { RolesList = [SystemRoles.ClientAdmin] };
        var clientHandler = new GetRolesHandler(repo, clientUser);
        var clientResult = await clientHandler.Handle(new GetRolesQuery(), CancellationToken.None);
        Assert.DoesNotContain(clientResult.Value, r => r.Name == SystemRoles.SystemAdmin);

        // SiteAdmin sees only Site scope
        var siteUser = new TestCurrentUser { RolesList = [SystemRoles.SiteAdmin] };
        var siteHandler = new GetRolesHandler(repo, siteUser);
        var siteResult = await siteHandler.Handle(new GetRolesQuery(), CancellationToken.None);
        Assert.All(siteResult.Value, r => Assert.Equal("Site", r.Scope));
    }

    [Fact]
    public async Task GetRoleById_ReturnsDetailedRole_WithPermissionsAndUserCount()
    {
        var repo = new InMemoryRoleAdminRepository();
        var user = new TestCurrentUser { RolesList = [SystemRoles.SystemAdmin] };
        var handler = new GetRoleByIdHandler(repo, user);

        var result = await handler.Handle(new GetRoleByIdQuery(5), CancellationToken.None);
        Assert.True(result.IsSuccess);
        Assert.Equal("GateOperator", result.Value.Name);
        Assert.Equal(3, result.Value.UserCount);
        Assert.Contains("tasks.view", result.Value.Permissions);
        Assert.Contains("gate-events.view", result.Value.Permissions);
    }

    [Fact]
    public async Task CreateRole_CreatesCustomRole_AndCopiesPermissions()
    {
        var repo = new InMemoryRoleAdminRepository();
        var user = new TestCurrentUser { RolesList = [SystemRoles.SystemAdmin] };
        var audit = new FakeAuditService();
        var handler = new CreateRoleHandler(repo, user, audit);

        var cmd = new CreateRoleCommand("Safety Auditor", "Reviews audits", "Site", CopyPermissionsFromRoleId: 5);
        var result = await handler.Handle(cmd, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal("Safety Auditor", result.Value.DisplayName);
        Assert.Equal("Site", result.Value.Scope);
        Assert.False(result.Value.IsSystem);
        Assert.Contains("tasks.view", result.Value.Permissions);
        Assert.Single(audit.WrittenEntries);
    }

    [Fact]
    public async Task CreateRole_DuplicateDisplayName_ReturnsInvalid()
    {
        var repo = new InMemoryRoleAdminRepository();
        var user = new TestCurrentUser { RolesList = [SystemRoles.SystemAdmin] };
        var audit = new FakeAuditService();
        var handler = new CreateRoleHandler(repo, user, audit);

        var cmd = new CreateRoleCommand("Gate Operator", "Duplicate", "Site");
        var result = await handler.Handle(cmd, CancellationToken.None);

        Assert.Equal(ResultStatus.Invalid, result.Status);
    }

    [Fact]
    public async Task UpdateRole_SystemRole_ReturnsInvalid()
    {
        var repo = new InMemoryRoleAdminRepository();
        var user = new TestCurrentUser { RolesList = [SystemRoles.SystemAdmin] };
        var audit = new FakeAuditService();
        var handler = new UpdateRoleHandler(repo, user, audit);

        var cmd = new UpdateRoleCommand(1, "New System Admin", "Desc");
        var result = await handler.Handle(cmd, CancellationToken.None);

        Assert.Equal(ResultStatus.Invalid, result.Status);
        Assert.Contains("System roles cannot be renamed", result.ValidationErrors.First().ErrorMessage);
    }

    [Fact]
    public async Task DeleteRole_AssignedToUsers_ReturnsConflict()
    {
        var repo = new InMemoryRoleAdminRepository();
        repo.Roles.Add(new Role { Id = 10, Name = "CustomOperator", DisplayName = "Custom Operator", Scope = RoleScope.Site, IsSystem = false });
        repo.UserCounts[10] = 5;

        var user = new TestCurrentUser { RolesList = [SystemRoles.SystemAdmin] };
        var audit = new FakeAuditService();
        var handler = new DeleteRoleHandler(repo, user, audit);

        var result = await handler.Handle(new DeleteRoleCommand(10), CancellationToken.None);
        Assert.Equal(ResultStatus.Conflict, result.Status);
        Assert.Contains("5 user(s)", result.Errors.First());
    }

    [Fact]
    public async Task DeleteRole_UnassignedCustomRole_Succeeds()
    {
        var repo = new InMemoryRoleAdminRepository();
        repo.Roles.Add(new Role { Id = 10, Name = "CustomOperator", DisplayName = "Custom Operator", Scope = RoleScope.Site, IsSystem = false });
        repo.UserCounts[10] = 0;

        var user = new TestCurrentUser { RolesList = [SystemRoles.SystemAdmin] };
        var audit = new FakeAuditService();
        var handler = new DeleteRoleHandler(repo, user, audit);

        var result = await handler.Handle(new DeleteRoleCommand(10), CancellationToken.None);
        Assert.True(result.IsSuccess);
        Assert.Null(repo.Roles.FirstOrDefault(r => r.Id == 10));
    }

    [Fact]
    public async Task UpdateRolePermissions_FullAccessRole_ReturnsInvalid()
    {
        var repo = new InMemoryRoleAdminRepository();
        var user = new TestCurrentUser { RolesList = [SystemRoles.SystemAdmin] };
        var audit = new FakeAuditService();
        var handler = new UpdateRolePermissionsHandler(repo, user, audit);

        var cmd = new UpdateRolePermissionsCommand(1, ["tasks.view"]);
        var result = await handler.Handle(cmd, CancellationToken.None);

        Assert.Equal(ResultStatus.Invalid, result.Status);
        Assert.Contains("full-access system roles", result.ValidationErrors.First().ErrorMessage);
    }

    [Fact]
    public async Task UpdateRolePermissions_UnknownCode_ReturnsInvalid()
    {
        var repo = new InMemoryRoleAdminRepository();
        var user = new TestCurrentUser { RolesList = [SystemRoles.SystemAdmin] };
        var audit = new FakeAuditService();
        var handler = new UpdateRolePermissionsHandler(repo, user, audit);

        var cmd = new UpdateRolePermissionsCommand(3, ["tasks.view", "fake.permission.code"]);
        var result = await handler.Handle(cmd, CancellationToken.None);

        Assert.Equal(ResultStatus.Invalid, result.Status);
        Assert.Contains("fake.permission.code", result.ValidationErrors.First().ErrorMessage);
    }

    [Fact]
    public async Task UpdateRolePermissions_ValidUpdate_UpdatesAndBumpsTokenVersion()
    {
        var repo = new InMemoryRoleAdminRepository();
        var user = new TestCurrentUser { RolesList = [SystemRoles.SystemAdmin] };
        var audit = new FakeAuditService();
        var handler = new UpdateRolePermissionsHandler(repo, user, audit);

        var cmd = new UpdateRolePermissionsCommand(5, ["tasks.view", "tasks.manage"]);
        var result = await handler.Handle(cmd, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(1, repo.BumpTokenVersionCallCount);
        Assert.Contains("tasks.manage", repo.RolePermissionsMap[5]);
        Assert.Single(audit.WrittenEntries);
    }

    [Fact]
    public async Task CreateRole_WithExplicitPermissions_SucceedsAndAssignsPermissions()
    {
        var repo = new InMemoryRoleAdminRepository();
        var user = new TestCurrentUser { RolesList = [SystemRoles.SystemAdmin] };
        var audit = new FakeAuditService();
        var handler = new CreateRoleHandler(repo, user, audit);

        var cmd = new CreateRoleCommand(
            DisplayName: "Stacker Specialist",
            Description: "Specialist for spot moves",
            Scope: "Site",
            Permissions: ["tasks.view", "gate-events.view"]);

        var result = await handler.Handle(cmd, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal("Stacker Specialist", result.Value.DisplayName);
        Assert.Equal("Site", result.Value.Scope);
        Assert.Contains("tasks.view", result.Value.Permissions);
        Assert.Contains("gate-events.view", result.Value.Permissions);
        Assert.Single(audit.WrittenEntries);
    }

    [Fact]
    public async Task CreateRole_WithUnknownPermissions_ReturnsInvalid()
    {
        var repo = new InMemoryRoleAdminRepository();
        var user = new TestCurrentUser { RolesList = [SystemRoles.SystemAdmin] };
        var audit = new FakeAuditService();
        var handler = new CreateRoleHandler(repo, user, audit);

        var cmd = new CreateRoleCommand(
            DisplayName: "Invalid Perms Role",
            Description: "Role with bad codes",
            Scope: "Site",
            Permissions: ["tasks.view", "nonexistent.code.xyz"]);

        var result = await handler.Handle(cmd, CancellationToken.None);

        Assert.Equal(ResultStatus.Invalid, result.Status);
        Assert.Contains("nonexistent.code.xyz", result.ValidationErrors.First().ErrorMessage);
    }

    [Fact]
    public async Task PermissionAuthorizationHandler_SystemAdmin_BypassesAllRequirements()
    {
        var handler = new PermissionAuthorizationHandler();
        var user = new ClaimsPrincipal(new ClaimsIdentity([
            new Claim("role", SystemRoles.SystemAdmin)
        ], "TestAuth"));

        var requirement = new PermissionRequirement("any.permission.whatsoever");
        var context = new AuthorizationHandlerContext([requirement], user, null);

        await handler.HandleAsync(context);

        Assert.True(context.HasSucceeded);
    }

    [Fact]
    public async Task PermissionAuthorizationHandler_MatchingPermissionClaim_Succeeds()
    {
        var handler = new PermissionAuthorizationHandler();
        var user = new ClaimsPrincipal(new ClaimsIdentity([
            new Claim("role", "STACKEROPER"),
            new Claim("permission", "spot-requests.view"),
            new Claim("permission", "tasks.view")
        ], "TestAuth"));

        var requirement = new PermissionRequirement("spot-requests.view");
        var context = new AuthorizationHandlerContext([requirement], user, null);

        await handler.HandleAsync(context);

        Assert.True(context.HasSucceeded);
    }

    [Fact]
    public async Task PermissionAuthorizationHandler_MissingPermissionClaim_DoesNotSucceed()
    {
        var handler = new PermissionAuthorizationHandler();
        var user = new ClaimsPrincipal(new ClaimsIdentity([
            new Claim("role", "STACKEROPER"),
            new Claim("permission", "tasks.view")
        ], "TestAuth"));

        var requirement = new PermissionRequirement("spot-requests.manage");
        var context = new AuthorizationHandlerContext([requirement], user, null);

        await handler.HandleAsync(context);

        Assert.False(context.HasSucceeded);
    }

    [Fact]
    public async Task PermissionAuthorizationHandler_PipeSeparatedPolicy_SucceedsIfAnyMatch()
    {
        var handler = new PermissionAuthorizationHandler();
        var user = new ClaimsPrincipal(new ClaimsIdentity([
            new Claim("role", "STACKEROPER"),
            new Claim("permission", "spot-requests.view")
        ], "TestAuth"));

        var requirement = new PermissionRequirement("tasks.view", "spot-requests.view");
        var context = new AuthorizationHandlerContext([requirement], user, null);

        await handler.HandleAsync(context);

        Assert.True(context.HasSucceeded);
    }

    [Fact]
    public async Task PermissionAuthorizationHandler_SiteAdmin_BlockedFromSuperAdminPermission()
    {
        var handler = new PermissionAuthorizationHandler();
        var user = new ClaimsPrincipal(new ClaimsIdentity([
            new Claim("role", SystemRoles.SiteAdmin)
        ], "TestAuth"));

        var requirement = new PermissionRequirement("sa.clients.manage");
        var context = new AuthorizationHandlerContext([requirement], user, null);

        await handler.HandleAsync(context);

        Assert.False(context.HasSucceeded);
    }
}
