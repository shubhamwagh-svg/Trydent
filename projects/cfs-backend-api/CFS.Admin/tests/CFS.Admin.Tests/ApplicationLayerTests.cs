using CFS.Admin.Application.Abstractions;
using CFS.Admin.Application.Common;
using CFS.Admin.Application.Users;
using CFS.Admin.Domain;
using Xunit;

namespace CFS.Admin.Tests;

public sealed class ApplicationLayerTests
{
    [Fact]
    public async Task CreateUserValidator_RejectsWeakPassword()
    {
        var validator = new CreateUserCommandValidator();
        var result = await validator.ValidateAsync(new CreateUserCommand(
            "operator1", "weak", "Test", "User", "test@example.com", null));

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, x => x.PropertyName == nameof(CreateUserCommand.Password));
    }


    [Fact]
    public async Task CreateUserValidator_RequiresClientIdForClientAdmin()
    {
        var validator = new CreateUserCommandValidator();
        var result = await validator.ValidateAsync(new CreateUserCommand(
            "clientadmin1", "Strong!Pass2026", "Client", "Admin", "clientadmin@example.com", null,
            ClientId: null, SiteId: null, Role: SystemRoles.ClientAdmin));

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, x => x.PropertyName == nameof(CreateUserCommand.ClientId));
    }

    [Fact]
    public async Task CreateUserValidator_AcceptsSystemAdminWithoutClientOrSite()
    {
        var validator = new CreateUserCommandValidator();
        var result = await validator.ValidateAsync(new CreateUserCommand(
            "systemadmin2", "Strong!Pass2026", "System", "Admin", "systemadmin2@example.com", null,
            ClientId: null, SiteId: null, Role: SystemRoles.SystemAdmin));

        Assert.True(result.IsValid);
    }

    [Fact]
    public async Task CreateUserValidator_RequiresSiteIdForSiteRole()
    {
        var validator = new CreateUserCommandValidator();
        var result = await validator.ValidateAsync(new CreateUserCommand(
            "siteadmin2", "Strong!Pass2026", "Site", "Admin", "siteadmin2@example.com", null,
            ClientId: null, SiteId: null, Role: SystemRoles.SiteAdmin));

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, x => x.PropertyName == nameof(CreateUserCommand.SiteId));
    }

    [Fact]
    public void SiteAdmin_CanManageOnlySelectedSite()
    {
        var clientId = Guid.NewGuid();
        var selectedSiteId = Guid.NewGuid();
        var currentUser = new TestCurrentUser(clientId, selectedSiteId, [SystemRoles.SiteAdmin]);

        Assert.True(AuthorizationRules.CanManageSite(currentUser, clientId, selectedSiteId));
        Assert.False(AuthorizationRules.CanManageSite(currentUser, clientId, Guid.NewGuid()));
        Assert.False(AuthorizationRules.CanManageClient(currentUser, clientId));
    }

    [Fact]
    public void ClientAdmin_CanManageAnySiteInsideSelectedClient_ButNotAnotherClient()
    {
        var clientId = Guid.NewGuid();
        var currentUser = new TestCurrentUser(clientId, null, [SystemRoles.ClientAdmin]);

        Assert.True(AuthorizationRules.CanManageClient(currentUser, clientId));
        Assert.True(AuthorizationRules.CanManageSite(currentUser, clientId, Guid.NewGuid()));
        Assert.False(AuthorizationRules.CanManageClient(currentUser, Guid.NewGuid()));
    }

    [Fact]
    public void ClientAdmin_ScopedClaim_AllowsAssignedClientWithoutSelectedContext()
    {
        var clientId = Guid.NewGuid();
        var currentUser = new TestCurrentUser(clientId, null, [SystemRoles.ClientAdmin]);
        Assert.True(AuthorizationRules.CanManageClient(currentUser, clientId));
        Assert.False(AuthorizationRules.CanManageClient(currentUser, Guid.NewGuid()));
    }

    [Fact]
    public void SiteAdmin_ScopedClaim_AllowsAssignedSiteWithoutSelectedContext()
    {
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var currentUser = new TestCurrentUser(clientId, siteId, [SystemRoles.SiteAdmin]);
        Assert.True(AuthorizationRules.CanManageSite(currentUser, clientId, siteId));
        Assert.False(AuthorizationRules.CanManageSite(currentUser, clientId, Guid.NewGuid()));
    }

    [Fact]
    public async Task GetMyNavigationModules_SystemAdmin_ReturnsAllModulesAndAllAdminSubmenus()
    {
        var currentUser = new TestCurrentUser(null, null, [SystemRoles.SystemAdmin]);
        var handler = new CFS.Admin.Application.Authentication.GetMyNavigationModulesHandler(currentUser);

        var result = await handler.Handle(new CFS.Admin.Application.Authentication.GetMyNavigationModulesQuery(), default);

        Assert.True(result.IsSuccess);
        var modules = result.Value;
        Assert.Contains(modules, m => m.Id == "dashboard");
        Assert.Contains(modules, m => m.Id == "gate-events");
        Assert.Contains(modules, m => m.Id == "tasks");
        Assert.Contains(modules, m => m.Id == "inventory");
        Assert.Contains(modules, m => m.Id == "yard-map");
        Assert.Contains(modules, m => m.Id == "reports");
        Assert.Contains(modules, m => m.Id == "alerts");
        Assert.Contains(modules, m => m.Id == "stacker-operator");

        var admin = modules.FirstOrDefault(m => m.Id == "admin");
        Assert.NotNull(admin);
        Assert.NotNull(admin.Children);
        Assert.Contains(admin.Children, c => c.Id == "clients");
        Assert.Contains(admin.Children, c => c.Id == "sites");
        Assert.Contains(admin.Children, c => c.Id == "users");
        Assert.Contains(admin.Children, c => c.Id == "roles");
    }

    [Fact]
    public async Task GetMyNavigationModules_ClientAdmin_ReturnsAllModulesAndAllAdminSubmenus()
    {
        var currentUser = new TestCurrentUser(Guid.NewGuid(), null, [SystemRoles.ClientAdmin]);
        var handler = new CFS.Admin.Application.Authentication.GetMyNavigationModulesHandler(currentUser);

        var result = await handler.Handle(new CFS.Admin.Application.Authentication.GetMyNavigationModulesQuery(), default);

        Assert.True(result.IsSuccess);
        var modules = result.Value;
        var admin = modules.FirstOrDefault(m => m.Id == "admin");
        Assert.NotNull(admin);
        Assert.NotNull(admin.Children);
        Assert.Contains(admin.Children, c => c.Id == "clients");
        Assert.Contains(admin.Children, c => c.Id == "sites");
        Assert.Contains(admin.Children, c => c.Id == "users");
        Assert.Contains(admin.Children, c => c.Id == "roles");
    }

    [Fact]
    public async Task GetMyNavigationModules_SiteAdmin_HidesClientSubmenuFromAdmin()
    {
        var currentUser = new TestCurrentUser(Guid.NewGuid(), Guid.NewGuid(), [SystemRoles.SiteAdmin]);
        var handler = new CFS.Admin.Application.Authentication.GetMyNavigationModulesHandler(currentUser);

        var result = await handler.Handle(new CFS.Admin.Application.Authentication.GetMyNavigationModulesQuery(), default);

        Assert.True(result.IsSuccess);
        var modules = result.Value;
        var admin = modules.FirstOrDefault(m => m.Id == "admin");
        Assert.NotNull(admin);
        Assert.NotNull(admin.Children);
        Assert.DoesNotContain(admin.Children, c => c.Id == "clients");
        Assert.Contains(admin.Children, c => c.Id == "sites");
        Assert.Contains(admin.Children, c => c.Id == "users");
        Assert.Contains(admin.Children, c => c.Id == "roles");
    }

    [Fact]
    public async Task GetMyNavigationModules_User_HidesEntireAdminMenu()
    {
        var currentUser = new TestCurrentUser(Guid.NewGuid(), Guid.NewGuid(), [SystemRoles.User]);
        var handler = new CFS.Admin.Application.Authentication.GetMyNavigationModulesHandler(currentUser);

        var result = await handler.Handle(new CFS.Admin.Application.Authentication.GetMyNavigationModulesQuery(), default);

        Assert.True(result.IsSuccess);
        var modules = result.Value;
        Assert.Contains(modules, m => m.Id == "dashboard");
        Assert.Contains(modules, m => m.Id == "gate-events");
        Assert.Contains(modules, m => m.Id == "tasks");
        Assert.Contains(modules, m => m.Id == "inventory");
        Assert.Contains(modules, m => m.Id == "yard-map");
        Assert.Contains(modules, m => m.Id == "reports");
        Assert.Contains(modules, m => m.Id == "alerts");
        Assert.Contains(modules, m => m.Id == "stacker-operator");

        var admin = modules.FirstOrDefault(m => m.Id == "admin");
        Assert.Null(admin);
    }

    private sealed class TestCurrentUser(Guid? clientId, Guid? siteId, IReadOnlyCollection<string> roles) : ICurrentUser
    {
        public bool IsAuthenticated => true;
        public Guid UserId { get; } = Guid.NewGuid();
        public string? UserName => "testuser";
        public Guid? ClientId => clientId;
        public Guid? SiteId => siteId;
        public IReadOnlyCollection<string> Roles => roles;
        public IReadOnlyCollection<string> Permissions => RolePermissionCatalog.Resolve(roles);
        public IReadOnlyCollection<Guid> AssignedClientIds => clientId.HasValue ? [clientId.Value] : [];
        public IReadOnlyCollection<Guid> AssignedSiteIds => siteId.HasValue ? [siteId.Value] : [];
        public bool IsInRole(string role) => roles.Contains(role, StringComparer.Ordinal);
        public bool HasPermission(string permission) => Permissions.Contains(permission, StringComparer.Ordinal);
        public bool HasClientRole(Guid requestedClientId, string role) => clientId == requestedClientId && IsInRole(role);
        public bool HasSiteRole(Guid requestedSiteId, string role) => siteId == requestedSiteId && IsInRole(role);
    }
}
