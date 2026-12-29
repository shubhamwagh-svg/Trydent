using Ardalis.Result;
using CFS.Admin.Application.Abstractions;
using CFS.Admin.Application.Auditing;
using CFS.Admin.Domain;
using Xunit;

namespace CFS.Admin.Tests;

public sealed class SystemAuditReportTests
{
    [Fact]
    public async Task GetAuditLogsHandler_UnauthenticatedUser_ReturnsUnauthorized()
    {
        var reader = new FakeAuditLogReportReader();
        var user = new FakeCurrentUser { IsAuthenticated = false };
        var handler = new GetAuditLogsHandler(reader, user);

        var result = await handler.Handle(new GetAuditLogsQuery(), CancellationToken.None);

        Assert.Equal(ResultStatus.Unauthorized, result.Status);
        Assert.False(reader.Called);
    }

    [Fact]
    public async Task GetAuditLogsHandler_NonAdminRequestsUnassignedSiteHeader_ReturnsForbidden()
    {
        var assignedSiteId = Guid.NewGuid();
        var otherSiteId = Guid.NewGuid();
        var clientId = Guid.NewGuid();

        var reader = new FakeAuditLogReportReader();
        var user = new FakeCurrentUser
        {
            IsAuthenticated = true,
            ClientId = clientId,
            AssignedClientIds = [clientId],
            AssignedSiteIds = [assignedSiteId],
            Roles = ["SiteAdmin"]
        };
        var handler = new GetAuditLogsHandler(reader, user);

        var result = await handler.Handle(
            new GetAuditLogsQuery(Category: "login", HeaderSiteId: otherSiteId),
            CancellationToken.None);

        Assert.Equal(ResultStatus.Forbidden, result.Status);
        Assert.False(reader.Called);
    }

    [Fact]
    public async Task GetAuditLogsHandler_ForwardsHeaderScopeCategoryAndClampedPaging()
    {
        var headerClientId = Guid.NewGuid();
        var headerSiteId = Guid.NewGuid();
        var from = DateTimeOffset.UtcNow.AddDays(-7);
        var to = DateTimeOffset.UtcNow;

        var reader = new FakeAuditLogReportReader();
        var user = new FakeCurrentUser
        {
            IsAuthenticated = true,
            ClientId = Guid.NewGuid(),
            AssignedClientIds = [headerClientId],
            AssignedSiteIds = [headerSiteId],
            Roles = ["SiteAdmin"]
        };
        var handler = new GetAuditLogsHandler(reader, user);

        var result = await handler.Handle(
            new GetAuditLogsQuery(
                Category: "users-roles",
                From: from,
                To: to,
                Page: 0,
                PageSize: 500,
                Q: "role",
                HeaderClientId: headerClientId,
                HeaderSiteId: headerSiteId),
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.True(reader.Called);
        Assert.Equal(headerClientId, reader.LastClientId);
        Assert.Equal(headerSiteId, reader.LastSiteId);
        Assert.False(reader.LastIsSystemAdmin);
        Assert.Equal("users-roles", reader.LastCategory);
        Assert.Equal(from, reader.LastFrom);
        Assert.Equal(to, reader.LastTo);
        Assert.Equal(1, reader.LastPage);
        Assert.Equal(100, reader.LastPageSize);
        Assert.Equal("role", reader.LastQ);
    }

    [Fact]
    public async Task GetAuditLogsHandler_SystemAdminAllowsAnySiteHeaderAndSingleAssignedSiteFallback()
    {
        var requestedSiteId = Guid.NewGuid();
        var reader = new FakeAuditLogReportReader();
        var user = new FakeCurrentUser
        {
            IsAuthenticated = true,
            Roles = [SystemRoles.SystemAdmin],
            AssignedSiteIds = [Guid.NewGuid()]
        };
        var handler = new GetAuditLogsHandler(reader, user);

        var result = await handler.Handle(
            new GetAuditLogsQuery(Category: "login", HeaderSiteId: requestedSiteId),
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.True(reader.LastIsSystemAdmin);
        Assert.Equal(requestedSiteId, reader.LastSiteId);
        Assert.Equal("login", reader.LastCategory);
        Assert.Equal(25, reader.LastPageSize);
    }

    [Fact]
    public async Task GetAuditLogsHandler_ClientAdminAllowsAnySiteInClientScope()
    {
        var clientId = Guid.NewGuid();
        var requestedSiteId = Guid.NewGuid();
        var reader = new FakeAuditLogReportReader();
        var user = new FakeCurrentUser
        {
            IsAuthenticated = true,
            ClientId = clientId,
            AssignedClientIds = [clientId],
            AssignedSiteIds = [Guid.NewGuid()],
            ClientRoles = new Dictionary<Guid, string[]> { [clientId] = [SystemRoles.ClientAdmin] }
        };
        var handler = new GetAuditLogsHandler(reader, user);

        var result = await handler.Handle(
            new GetAuditLogsQuery(HeaderSiteId: requestedSiteId),
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(clientId, reader.LastClientId);
        Assert.Equal(requestedSiteId, reader.LastSiteId);
    }

    private sealed class FakeAuditLogReportReader : IAuditLogReportReader
    {
        public bool Called { get; private set; }
        public Guid? LastClientId { get; private set; }
        public Guid? LastSiteId { get; private set; }
        public bool LastIsSystemAdmin { get; private set; }
        public string? LastCategory { get; private set; }
        public DateTimeOffset? LastFrom { get; private set; }
        public DateTimeOffset? LastTo { get; private set; }
        public int LastPage { get; private set; }
        public int LastPageSize { get; private set; }
        public string? LastQ { get; private set; }

        public Task<AuditLogPagedResponse> GetAuditLogsPagedAsync(
            Guid? clientId,
            Guid? siteId,
            bool isSystemAdmin,
            string? category,
            DateTimeOffset? from,
            DateTimeOffset? to,
            int page,
            int pageSize,
            string? q,
            CancellationToken ct = default)
        {
            Called = true;
            LastClientId = clientId;
            LastSiteId = siteId;
            LastIsSystemAdmin = isSystemAdmin;
            LastCategory = category;
            LastFrom = from;
            LastTo = to;
            LastPage = page;
            LastPageSize = pageSize;
            LastQ = q;

            return Task.FromResult(new AuditLogPagedResponse(
                Items: [],
                Page: page,
                PageSize: pageSize,
                TotalCount: 0,
                TotalPages: 0));
        }
    }

    private sealed class FakeCurrentUser : ICurrentUser
    {
        public bool IsAuthenticated { get; init; }
        public Guid UserId { get; init; } = Guid.NewGuid();
        public string? UserName { get; init; } = "tester@example.com";
        public Guid? ClientId { get; init; }
        public Guid? SiteId { get; init; }
        public IReadOnlyCollection<string> Roles { get; init; } = [];
        public IReadOnlyCollection<string> Permissions { get; init; } = [];
        public IReadOnlyCollection<Guid> AssignedClientIds { get; init; } = [];
        public IReadOnlyCollection<Guid> AssignedSiteIds { get; init; } = [];
        public Dictionary<Guid, string[]> ClientRoles { get; init; } = new();

        public bool IsInRole(string role) => Roles.Contains(role, StringComparer.OrdinalIgnoreCase);
        public bool HasPermission(string permission) => Permissions.Contains(permission, StringComparer.OrdinalIgnoreCase);
        public bool HasClientRole(Guid clientId, string role) =>
            ClientRoles.TryGetValue(clientId, out var roles) && roles.Contains(role, StringComparer.OrdinalIgnoreCase);
        public bool HasSiteRole(Guid siteId, string role) => AssignedSiteIds.Contains(siteId);
    }
}
