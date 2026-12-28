using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using CFS.Admin.Application.Abstractions;
using CFS.Admin.Application.Clients;
using CFS.Admin.Application.Common;
using CFS.Admin.Application.Dashboard;
using CFS.Admin.Application.Roles;
using CFS.Admin.Application.Sites;
using CFS.Admin.Application.Users;
using CFS.Admin.Domain;
using Xunit;

namespace CFS.Admin.Tests;

public sealed class NewEndpointsTests
{
    [Fact]
    public void ClientQueryFilter_DefaultValues_AreCorrect()
    {
        var filter = new ClientQueryFilter();
        Assert.Equal(1, filter.Page);
        Assert.Equal(10, filter.PageSize);
        Assert.Null(filter.Sort);
        Assert.Null(filter.Search);
        Assert.Null(filter.Status);
        Assert.Null(filter.PlanId);
        Assert.Null(filter.From);
        Assert.Null(filter.To);
    }

    [Fact]
    public void SiteQueryFilter_DefaultValues_AreCorrect()
    {
        var filter = new SiteQueryFilter();
        Assert.Equal(1, filter.Page);
        Assert.Equal(10, filter.PageSize);
        Assert.Null(filter.Sort);
        Assert.Null(filter.Search);
        Assert.Null(filter.Status);
        Assert.Null(filter.Region);
        Assert.Null(filter.Country);
        Assert.Null(filter.ClientId);
    }

    [Fact]
    public void UserQueryFilter_DefaultValues_AreCorrect()
    {
        var filter = new UserQueryFilter();
        Assert.Equal(1, filter.Page);
        Assert.Equal(10, filter.PageSize);
        Assert.Null(filter.Sort);
        Assert.Null(filter.Search);
        Assert.Null(filter.Status);
        Assert.Null(filter.RoleId);
        Assert.Null(filter.Role);
        Assert.Null(filter.ClientId);
        Assert.Null(filter.SiteId);
    }

    [Fact]
    public async Task CreateSiteValidator_RejectsInvalidLatitudeAndLongitude()
    {
        var validator = new CreateSiteCommandValidator();

        var invalidLat = new CreateSiteCommand(
            ClientId: Guid.NewGuid(),
            Name: "Test Site",
            Code: "TS01",
            Latitude: 95.0);

        var resultLat = await validator.ValidateAsync(invalidLat);
        Assert.False(resultLat.IsValid);
        Assert.Contains(resultLat.Errors, e => e.PropertyName == nameof(CreateSiteCommand.Latitude));

        var invalidLng = new CreateSiteCommand(
            ClientId: Guid.NewGuid(),
            Name: "Test Site",
            Code: "TS01",
            Longitude: 185.0);

        var resultLng = await validator.ValidateAsync(invalidLng);
        Assert.False(resultLng.IsValid);
        Assert.Contains(resultLng.Errors, e => e.PropertyName == nameof(CreateSiteCommand.Longitude));
    }

    [Fact]
    public async Task CreateSiteValidator_RejectsInvalidEmailAndNegativeCapacity()
    {
        var validator = new CreateSiteCommandValidator();

        var invalidEmail = new CreateSiteCommand(
            ClientId: Guid.NewGuid(),
            Name: "Test Site",
            Code: "TS01",
            ContactEmail: "invalid-email-string");

        var resultEmail = await validator.ValidateAsync(invalidEmail);
        Assert.False(resultEmail.IsValid);
        Assert.Contains(resultEmail.Errors, e => e.PropertyName == nameof(CreateSiteCommand.ContactEmail));

        var invalidCap = new CreateSiteCommand(
            ClientId: Guid.NewGuid(),
            Name: "Test Site",
            Code: "TS01",
            DefaultContainerCapacity: -5);

        var resultCap = await validator.ValidateAsync(invalidCap);
        Assert.False(resultCap.IsValid);
        Assert.Contains(resultCap.Errors, e => e.PropertyName == nameof(CreateSiteCommand.DefaultContainerCapacity));
    }

    [Fact]
    public async Task CreateSiteValidator_AcceptsValidSiteMetadata()
    {
        var validator = new CreateSiteCommandValidator();

        var validSite = new CreateSiteCommand(
            ClientId: Guid.NewGuid(),
            Name: "Nhava Sheva ICD",
            Code: "NS-ICD",
            Type: "Inland Container Depot",
            Address: "Sector 11, Port Area",
            City: "Navi Mumbai",
            State: "Maharashtra",
            Region: "South Asia",
            Country: "India",
            Latitude: 18.9496,
            Longitude: 72.9525,
            ContactEmail: "ops@nhavasheva-icd.com",
            ContactPhone: "+912227400000",
            Status: "Active",
            TimeZone: "Asia/Kolkata",
            OperatingHours: "08:00 - 20:00",
            DateFormat: "DD/MM/YYYY",
            DefaultContainerCapacity: 5000,
            GateOperationEnabled: true,
            NotificationsEnabled: true);

        var result = await validator.ValidateAsync(validSite);
        Assert.True(result.IsValid);
    }

    [Fact]
    public async Task UpdateSiteValidator_ValidatesBoundsProperly()
    {
        var validator = new UpdateSiteCommandValidator();

        var invalidSite = new UpdateSiteCommand(
            SiteId: Guid.NewGuid(),
            ClientId: Guid.NewGuid(),
            Name: "",
            Code: "",
            Latitude: -95.0,
            Longitude: 200.0,
            DefaultContainerCapacity: 0);

        var result = await validator.ValidateAsync(invalidSite);
        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.PropertyName == nameof(UpdateSiteCommand.Name));
        Assert.Contains(result.Errors, e => e.PropertyName == nameof(UpdateSiteCommand.Code));
        Assert.Contains(result.Errors, e => e.PropertyName == nameof(UpdateSiteCommand.Latitude));
        Assert.Contains(result.Errors, e => e.PropertyName == nameof(UpdateSiteCommand.Longitude));
    }

    [Fact]
    public async Task InviteUserHandler_CreatesUserWith48HourToken_AndPendingStatus()
    {
        var repo = new FakeAdminRepository();
        var uow = new FakeUnitOfWork();
        var currentUser = new FakeCurrentUser("admin", SystemRoles.SystemAdmin);
        var passwords = new FakePasswordService();
        var audit = new FakeAuditService();

        var handler = new UserHandlers(repo, uow, currentUser, passwords, audit);

        var command = new InviteUserCommand(
            UserName: "new.operator",
            FirstName: "New",
            LastName: "Operator",
            Email: "new.operator@example.com",
            MobileNumber: "+1987654321",
            Designation: "Gate Supervisor");

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.NotNull(repo.AddedUser);
        Assert.Equal("new.operator", repo.AddedUser.UserName);
        Assert.Equal("Invited", repo.AddedUser.Status);
        Assert.Equal("Pending", repo.AddedUser.InvitationStatus);
        Assert.NotNull(repo.AddedUser.InvitationTokenHash);
        Assert.True(repo.AddedUser.InvitationExpiry > DateTimeOffset.UtcNow.AddHours(47));
        Assert.True(repo.AddedUser.InvitationExpiry <= DateTimeOffset.UtcNow.AddHours(49));
        Assert.NotNull(result.Value.InvitationToken);
        Assert.True(uow.Saved);
    }

    [Fact]
    public async Task BulkUserStatus_PreventsDeactivating_LastSuperAdmin()
    {
        var superAdminId = Guid.NewGuid();
        var repo = new FakeAdminRepository
        {
            SuperAdminCount = 1,
            MockUser = new User
            {
                Id = superAdminId,
                UserName = "superadmin",
                NormalizedUserName = "SUPERADMIN",
                FirstName = "Super",
                LastName = "Admin",
                IsSystemAdmin = true,
                IsActive = true
            }
        };

        var uow = new FakeUnitOfWork();
        var currentUser = new FakeCurrentUser("admin", SystemRoles.SystemAdmin);
        var passwords = new FakePasswordService();
        var audit = new FakeAuditService();

        var handler = new UserHandlers(repo, uow, currentUser, passwords, audit);

        var result = await handler.Handle(new BulkUserStatusCommand([superAdminId], "Inactive"), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Equal(Ardalis.Result.ResultStatus.Conflict, result.Status);
        Assert.Contains("remaining active Super Administrator", string.Join(" ", result.Errors));
    }

    [Fact]
    public async Task UnlockUser_ClearsLockout_AndWritesAudit()
    {
        var lockedUserId = Guid.NewGuid();
        var repo = new FakeAdminRepository
        {
            MockUser = new User
            {
                Id = lockedUserId,
                UserName = "lockeduser",
                NormalizedUserName = "LOCKEDUSER",
                FirstName = "Locked",
                LastName = "User",
                Status = "Locked",
                FailedLoginCount = 5,
                LockoutEnd = DateTimeOffset.UtcNow.AddMinutes(30)
            }
        };

        var uow = new FakeUnitOfWork();
        var currentUser = new FakeCurrentUser("admin", SystemRoles.SystemAdmin);
        var passwords = new FakePasswordService();
        var audit = new FakeAuditService();

        var handler = new UserHandlers(repo, uow, currentUser, passwords, audit);

        var result = await handler.Handle(new UnlockUserCommand(lockedUserId), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(lockedUserId, repo.UnlockedUserId);
        Assert.Contains(audit.Entries, e => e.Action == "UserUnlocked");
    }

    [Fact]
    public async Task SiteValidators_ValidateAutoTaskAndAutoTaskUpdatedTime()
    {
        var createValidator = new CreateSiteCommandValidator();
        var updateValidator = new UpdateSiteCommandValidator();

        var validCreate = new CreateSiteCommand(
            ClientId: Guid.NewGuid(),
            Name: "AutoTask Site",
            Code: "AT01",
            AutoTask: "ON",
            AutoTaskUpdatedBy: "ops.admin",
            AutoTaskUpdatedTime: "");
        Assert.True((await createValidator.ValidateAsync(validCreate)).IsValid);

        var validIsoCreate = validCreate with { AutoTask = "off", AutoTaskUpdatedTime = "2026-12-15T12:30:00Z" };
        Assert.True((await createValidator.ValidateAsync(validIsoCreate)).IsValid);

        var invalidSetting = validCreate with { AutoTask = "enabled" };
        var settingRes = await createValidator.ValidateAsync(invalidSetting);
        Assert.False(settingRes.IsValid);
        Assert.Contains(settingRes.Errors, e => e.PropertyName == nameof(CreateSiteCommand.AutoTask));

        var invalidTime = new UpdateSiteCommand(
            SiteId: Guid.NewGuid(),
            ClientId: Guid.NewGuid(),
            Name: "AutoTask Site",
            Code: "AT01",
            AutoTask: "off",
            AutoTaskUpdatedTime: "not-a-date");
        var timeRes = await updateValidator.ValidateAsync(invalidTime);
        Assert.False(timeRes.IsValid);
        Assert.Contains(timeRes.Errors, e => e.PropertyName == nameof(UpdateSiteCommand.AutoTaskUpdatedTime));
    }

    [Fact]
    public async Task CreateSiteHandler_PersistsDefaultOff_AndNormalizedAutoTaskFields()
    {
        var client = new Client { Id = Guid.NewGuid(), DatabaseId = 10, Name = "CFS Client", IsActive = true };
        var repo = new FakeAdminRepository { MockClient = client };
        var uow = new FakeUnitOfWork();
        var currentUser = new FakeCurrentUser("site.admin", SystemRoles.SystemAdmin);
        var audit = new FakeAuditService();
        var handler = new CreateSiteHandler(repo, uow, currentUser, audit);

        var defaultCmd = new CreateSiteCommand(ClientId: client.Id, Name: "Default Off Site", Code: "DOS1", AutoTask: "", AutoTaskUpdatedBy: "", AutoTaskUpdatedTime: "");
        var defaultRes = await handler.Handle(defaultCmd, CancellationToken.None);

        Assert.True(defaultRes.IsSuccess);
        Assert.NotNull(repo.AddedSite);
        Assert.Equal("off", repo.AddedSite!.AutoTask);
        Assert.Equal("site.admin", repo.AddedSite.AutoTaskUpdatedBy);
        Assert.NotNull(repo.AddedSite.AutoTaskUpdatedTime);
        Assert.Equal("off", defaultRes.Value.AutoTask);

        var updatedAt = DateTimeOffset.Parse("2026-12-15T10:15:00Z");
        var onCmd = new CreateSiteCommand(
            ClientId: client.Id,
            Name: "Auto On Site",
            Code: "AOS1",
            AutoTask: "ON",
            AutoTaskUpdatedBy: "custom.user",
            AutoTaskUpdatedTime: "2026-12-15T10:15:00Z");
        var onRes = await handler.Handle(onCmd, CancellationToken.None);

        Assert.True(onRes.IsSuccess);
        Assert.Equal("on", repo.AddedSite!.AutoTask);
        Assert.Equal("custom.user", repo.AddedSite.AutoTaskUpdatedBy);
        Assert.Equal(updatedAt, repo.AddedSite.AutoTaskUpdatedTime);
        Assert.Equal("on", onRes.Value.AutoTask);
        Assert.Equal("custom.user", onRes.Value.AutoTaskUpdatedBy);
        Assert.Equal(updatedAt, onRes.Value.AutoTaskUpdatedTime);
    }

    [Fact]
    public async Task UpdateSiteHandler_TogglesAutoTask_AndPreservesWhenOmitted()
    {
        var client = new Client { Id = Guid.NewGuid(), DatabaseId = 11, Name = "CFS Client", IsActive = true };
        var site = new Site
        {
            Id = Guid.NewGuid(),
            DatabaseId = 55,
            ClientDatabaseId = client.DatabaseId,
            Client = client,
            Name = "Panvel",
            Code = "PNV1",
            AutoTask = "off"
        };

        var repo = new FakeAdminRepository { MockSite = site };
        var uow = new FakeUnitOfWork();
        var currentUser = new FakeCurrentUser("ops.manager", SystemRoles.SystemAdmin);
        var audit = new FakeAuditService();
        var handler = new UpdateSiteHandler(repo, uow, currentUser, audit);

        // 1. Toggle on with empty timestamp -> stamps currentUser + current UTC time
        var turnOn = await handler.Handle(new UpdateSiteCommand(
            SiteId: site.Id,
            ClientId: client.Id,
            Name: "Panvel",
            Code: "PNV1",
            AutoTask: "ON",
            AutoTaskUpdatedBy: "",
            AutoTaskUpdatedTime: ""), CancellationToken.None);

        Assert.True(turnOn.IsSuccess);
        Assert.Equal("on", site.AutoTask);
        Assert.Equal("ops.manager", site.AutoTaskUpdatedBy);
        Assert.NotNull(site.AutoTaskUpdatedTime);

        var firstStamp = site.AutoTaskUpdatedTime;

        // 2. Subsequent PUT omitting AutoTask -> preserves existing "on" and timestamp
        var keepOn = await handler.Handle(new UpdateSiteCommand(
            SiteId: site.Id,
            ClientId: client.Id,
            Name: "Panvel Updated",
            Code: "PNV1",
            AutoTask: null,
            AutoTaskUpdatedBy: null,
            AutoTaskUpdatedTime: null), CancellationToken.None);

        Assert.True(keepOn.IsSuccess);
        Assert.Equal("on", site.AutoTask);
        Assert.Equal(firstStamp, site.AutoTaskUpdatedTime);

        // 3. Toggle off with explicit updater/timestamp
        var explicitTime = DateTimeOffset.Parse("2026-12-15T18:00:00Z");
        var turnOff = await handler.Handle(new UpdateSiteCommand(
            SiteId: site.Id,
            ClientId: client.Id,
            Name: "Panvel Updated",
            Code: "PNV1",
            AutoTask: "off",
            AutoTaskUpdatedBy: "supervisor",
            AutoTaskUpdatedTime: "2026-12-15T18:00:00Z"), CancellationToken.None);

        Assert.True(turnOff.IsSuccess);
        Assert.Equal("off", site.AutoTask);
        Assert.Equal("supervisor", site.AutoTaskUpdatedBy);
        Assert.Equal(explicitTime, site.AutoTaskUpdatedTime);
    }

    private sealed class AutoTaskSamplePayload
    {
        [JsonConverter(typeof(FlexibleAutoTaskStringConverter))]
        public string? AutoTask { get; set; }
    }

    [Theory]
    [InlineData("{\"autoTask\": false}", "off")]
    [InlineData("{\"autoTask\": true}", "on")]
    [InlineData("{\"autoTask\": \"off\"}", "off")]
    [InlineData("{\"autoTask\": \"on\"}", "on")]
    [InlineData("{\"autoTask\": \"  ON  \"}", "ON")]
    [InlineData("{\"autoTask\": null}", null)]
    [InlineData("{\"autoTask\": \"   \"}", null)]
    [InlineData("{}", null)]
    public void FlexibleAutoTaskStringConverter_HandlesBooleansAndStrings(string json, string? expected)
    {
        var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        var parsed = JsonSerializer.Deserialize<AutoTaskSamplePayload>(json, options);

        Assert.NotNull(parsed);
        Assert.Equal(expected, parsed!.AutoTask);
    }

    [Theory]
    [InlineData("{\"autoTask\": 123}")]
    [InlineData("{\"autoTask\": {}}")]
    [InlineData("{\"autoTask\": []}")]
    public void FlexibleAutoTaskStringConverter_RejectsInvalidTokenTypes(string json)
    {
        var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<AutoTaskSamplePayload>(json, options));
    }

    // ============================================================
    // Test Fakes
    // ============================================================

    private sealed class FakeUnitOfWork : IUnitOfWork
    {
        public bool Saved { get; private set; }
        public Task<int> SaveChangesAsync(CancellationToken ct = default)
        {
            Saved = true;
            return Task.FromResult(1);
        }
    }

    private sealed class FakePasswordService : IPasswordService
    {
        public string Hash(User user, string password) => "hashed_pwd";
        public bool Verify(User user, string hash, string password) => true;
    }

    private sealed class FakeAuditService : IAuditService
    {
        public List<AuditEntry> Entries { get; } = [];
        public Task WriteAsync(AuditEntry entry, CancellationToken ct = default)
        {
            Entries.Add(entry);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeCurrentUser(string userName, params string[] roles) : ICurrentUser
    {
        public bool IsAuthenticated => true;
        public Guid UserId { get; } = Guid.NewGuid();
        public string? UserName => userName;
        public Guid? ClientId => null;
        public Guid? SiteId => null;
        public IReadOnlyCollection<string> Roles => roles;
        public IReadOnlyCollection<string> Permissions => [];
        public IReadOnlyCollection<Guid> AssignedClientIds => [];
        public IReadOnlyCollection<Guid> AssignedSiteIds => [];
        public bool IsInRole(string role) => roles.Contains(role, StringComparer.Ordinal);
        public bool HasPermission(string permission) => false;
        public bool HasClientRole(Guid clientId, string role) => false;
        public bool HasSiteRole(Guid siteId, string role) => false;
    }

    private sealed class FakeAdminRepository : IAdminRepository
    {
        public User? AddedUser { get; private set; }
        public User? MockUser { get; set; }
        public Client? MockClient { get; set; }
        public Site? MockSite { get; set; }
        public Site? AddedSite { get; private set; }
        public int SuperAdminCount { get; set; } = 2;
        public Guid? UnlockedUserId { get; private set; }

        public void AddUser(User user) => AddedUser = user;
        public Task<bool> UserNameExistsAsync(string normalized, Guid? exceptUserId = null, CancellationToken ct = default) => Task.FromResult(false);
        public Task<bool> EmailExistsAsync(string normalized, Guid? exceptUserId = null, CancellationToken ct = default) => Task.FromResult(false);
        public Task<User?> GetUserAsync(Guid id, UserLoad load = UserLoad.Basic, bool tracking = true, CancellationToken ct = default) => Task.FromResult(MockUser);
        public Task<int> GetActiveSuperAdminCountAsync(CancellationToken ct = default) => Task.FromResult(SuperAdminCount);
        public Task UnlockUserAsync(Guid id, CancellationToken ct = default)
        {
            UnlockedUserId = id;
            return Task.CompletedTask;
        }
        public Task<int> BulkUpdateUserStatusAsync(IEnumerable<Guid> userIds, bool active, string status, CancellationToken ct = default) => Task.FromResult(userIds.Count());

        public Task<Client?> GetClientAsync(Guid id, bool tracking = true, CancellationToken ct = default) => Task.FromResult(MockClient);
        public Task<IReadOnlyList<Client>> GetAllClientsAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Client>>([]);
        public Task<IReadOnlyList<Client>> GetAccessibleClientsAsync(long userDatabaseId, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Client>>([]);
        public void AddClient(Client client) { }
        public Task DeactivateSitesForClientAsync(long clientDatabaseId, CancellationToken ct = default) => Task.CompletedTask;
        public Task<Site?> GetSiteAsync(Guid id, bool includeClient = false, bool tracking = true, CancellationToken ct = default) => Task.FromResult(MockSite);
        public Task<IReadOnlyList<Site>> GetSitesByClientAsync(long clientDatabaseId, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Site>>([]);
        public Task<IReadOnlyList<Site>> GetAccessibleSitesAsync(long userDatabaseId, bool isSystemAdmin, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Site>>([]);
        public Task<bool> SiteCodeExistsAsync(long clientDatabaseId, string code, Guid? exceptSiteId = null, CancellationToken ct = default) => Task.FromResult(false);
        public void AddSite(Site site) => AddedSite = site;
        public Task<User?> GetUserByNormalizedLoginAsync(string normalized, CancellationToken ct = default) => Task.FromResult<User?>(null);
        public Task<IReadOnlyList<User>> GetUsersByClientAsync(long clientDatabaseId, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<User>>([]);
        public Task<IReadOnlyList<User>> GetUsersBySiteAsync(long siteDatabaseId, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<User>>([]);
        public Task<Role?> GetRoleAsync(string name, RoleScope scope, CancellationToken ct = default) => Task.FromResult<Role?>(null);
        public Task<IReadOnlyList<Role>> GetRolesAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Role>>([]);
        public Task<Role?> GetRoleByIdAsync(int id, bool includePermissions = false, CancellationToken ct = default) => Task.FromResult<Role?>(null);
        public Task<IReadOnlyList<RoleDto>> GetDetailedRolesAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<RoleDto>>([]);
        public Task<RoleDto?> GetDetailedRoleAsync(int id, CancellationToken ct = default) => Task.FromResult<RoleDto?>(null);
        public Task<bool> RoleDisplayNameExistsAsync(string displayName, RoleScope scope, int? exceptRoleId = null, CancellationToken ct = default) => Task.FromResult(false);
        public Task<int> GetRoleAssignedUserCountAsync(int roleId, CancellationToken ct = default) => Task.FromResult(0);
        public void AddRole(Role role) { }
        public void DeleteRole(Role role) { }
        public Task<IReadOnlyList<Permission>> GetPermissionsAsync(string? portal = null, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Permission>>([]);
        public Task<IReadOnlyList<string>> ValidatePermissionCodesAsync(IEnumerable<string> codes, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<string>>([]);
        public Task UpdateRolePermissionsAsync(int roleId, IEnumerable<string> permissionCodes, CancellationToken ct = default) => Task.CompletedTask;
        public Task<int> BumpTokenVersionForRoleUsersAsync(int roleId, CancellationToken ct = default) => Task.FromResult(0);
        public Task<IReadOnlyList<string>> GetUserEffectivePermissionsAsync(long userDatabaseId, bool isSystemAdmin, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<string>>([]);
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
        public Task<PagedResult<ClientDetailDto>> GetClientsPagedAsync(ClientQueryFilter filter, CancellationToken ct = default) => Task.FromResult<PagedResult<ClientDetailDto>>(null!);
        public Task<ClientSummaryCountsDto> GetClientsSummaryAsync(DateTimeOffset? from, DateTimeOffset? to, CancellationToken ct = default) => Task.FromResult<ClientSummaryCountsDto>(null!);
        public Task<ClientDetailDto?> GetClientDetailAsync(Guid id, CancellationToken ct = default) => Task.FromResult<ClientDetailDto?>(null);
        public Task<bool> ClientCodeExistsAsync(string code, Guid? exceptClientId = null, CancellationToken ct = default) => Task.FromResult(false);
        public Task<bool> ClientNameExistsAsync(string name, Guid? exceptClientId = null, CancellationToken ct = default) => Task.FromResult(false);
        public Task UpdateClientLogoAsync(Guid id, string? logoKey, CancellationToken ct = default) => Task.CompletedTask;
        public Task UpdateClientStatusAsync(Guid id, string status, CancellationToken ct = default) => Task.CompletedTask;
        public Task<PagedResult<SiteDetailDto>> GetSitesPagedAsync(SiteQueryFilter filter, CancellationToken ct = default) => Task.FromResult<PagedResult<SiteDetailDto>>(null!);
        public Task<SiteSummaryCountsDto> GetSitesSummaryAsync(DateTimeOffset? from, DateTimeOffset? to, Guid? clientId = null, CancellationToken ct = default) => Task.FromResult<SiteSummaryCountsDto>(null!);
        public Task<SiteDetailDto?> GetSiteDetailAsync(Guid id, CancellationToken ct = default) => Task.FromResult<SiteDetailDto?>(null);
        public Task<IReadOnlyList<SiteLocationDto>> GetSiteLocationsAsync(Guid siteId, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<SiteLocationDto>>([]);
        public Task<SiteLocation?> GetSiteLocationAsync(Guid siteId, Guid locId, CancellationToken ct = default) => Task.FromResult<SiteLocation?>(null);
        public void AddSiteLocation(SiteLocation location) { }
        public Task<IReadOnlyList<SiteAssignedUserDto>> GetSiteAssignedUsersAsync(Guid siteId, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<SiteAssignedUserDto>>([]);
        public Task RemoveSiteUserAssignmentAsync(Guid siteId, Guid userId, CancellationToken ct = default) => Task.CompletedTask;
        public Task<PagedResult<UserListItemDto>> GetUsersPagedAsync(UserQueryFilter filter, CancellationToken ct = default) => Task.FromResult<PagedResult<UserListItemDto>>(null!);
        public Task<UserSummaryCountsDto> GetUsersSummaryAsync(DateTimeOffset? from, DateTimeOffset? to, Guid? clientId = null, CancellationToken ct = default) => Task.FromResult<UserSummaryCountsDto>(null!);
        public Task<UserDetailDto?> GetUserDetailAsync(Guid id, CancellationToken ct = default) => Task.FromResult<UserDetailDto?>(null);
        public Task<IReadOnlyList<RecentActivityDto>> GetUserActivityAsync(Guid userId, int limit = 20, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<RecentActivityDto>>([]);
    }
}
