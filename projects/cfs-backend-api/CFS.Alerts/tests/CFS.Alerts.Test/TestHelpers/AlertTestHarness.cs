using CFS.Alerts.Application;
using CFS.Alerts.Application.Abstractions;
using CFS.Alerts.Application.DTOs;
using CFS.Alerts.Application.Evaluation;
using CFS.Alerts.Domain.Enums;
using CFS.Alerts.Infrastructure.Data;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CFS.Alerts.Test.TestHelpers;

public sealed class FakeRealtimeDispatcher : IAlertRealtimeDispatcher
{
    public List<AlertRealtimeEventDto> Raised { get; } = [];
    public List<AlertRealtimeEventDto> Updated { get; } = [];
    public List<DeviceStatusChangedEventDto> DeviceChanges { get; } = [];

    public Task DispatchAlertRaisedAsync(AlertRealtimeEventDto payload, CancellationToken ct = default)
    {
        Raised.Add(payload);
        return Task.CompletedTask;
    }

    public Task DispatchAlertUpdatedAsync(AlertRealtimeEventDto payload, CancellationToken ct = default)
    {
        Updated.Add(payload);
        return Task.CompletedTask;
    }

    public Task DispatchDeviceStatusChangedAsync(DeviceStatusChangedEventDto payload, CancellationToken ct = default)
    {
        DeviceChanges.Add(payload);
        return Task.CompletedTask;
    }
}

public sealed class FakeNotificationSender : INotificationSender
{
    public List<NotificationRequest> Sent { get; } = [];

    public Task<NotificationResult> SendAsync(NotificationRequest request, CancellationToken ct = default)
    {
        Sent.Add(request);
        return Task.FromResult(new NotificationResult(true, "SENT"));
    }
}

public sealed class FakeGateDataReader : IGateDataReader
{
    public ServiceProbeResult Health { get; set; } = new("CFS.Gate", true);
    public GateEvaluationSnapshot Snapshot { get; set; } = EmptyGateSnapshot();

    public Task<ServiceProbeResult> CheckHealthAsync(CancellationToken ct = default) => Task.FromResult(Health);
    public Task<IReadOnlyList<TenantSiteScope>> GetActiveTenantsAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<TenantSiteScope>>([]);
    public Task<GateEvaluationSnapshot> GetSiteSnapshotAsync(Guid clientId, Guid siteId, DateTimeOffset lookbackSince, CancellationToken ct = default)
        => Task.FromResult(Snapshot);

    public static GateEvaluationSnapshot EmptyGateSnapshot() => new([], [], [], [], [], [], [], [], [], [], []);
}

public sealed class FakeYardOpsDataReader : IYardOpsDataReader
{
    public ServiceProbeResult Health { get; set; } = new("CFS.YardOps", true);
    public YardOpsEvaluationSnapshot Snapshot { get; set; } = EmptyYardSnapshot();

    public Task<ServiceProbeResult> CheckHealthAsync(CancellationToken ct = default) => Task.FromResult(Health);
    public Task<YardOpsEvaluationSnapshot> GetSiteSnapshotAsync(Guid clientId, Guid siteId, DateTimeOffset lookbackSince, CancellationToken ct = default)
        => Task.FromResult(Snapshot);

    public static YardOpsEvaluationSnapshot EmptyYardSnapshot() => new([], [], [], [], [], [], [], []);
}

public sealed class FakeAdminDataReader : IAdminDataReader
{
    public ServiceProbeResult Health { get; set; } = new("CFS.Admin", true);
    public AdminEvaluationSnapshot Snapshot { get; set; } = EmptyAdminSnapshot();
    public List<string> LoggedInUserEmails { get; } = [];
    public Dictionary<Guid, string> EmailsByUserId { get; } = [];
    public Dictionary<(Guid ClientId, Guid SiteId, AlertModule Module), RoleUserContacts> RoleContactsByScope { get; } = [];

    public Task<ServiceProbeResult> CheckHealthAsync(CancellationToken ct = default) => Task.FromResult(Health);
    public Task<AdminEvaluationSnapshot> GetSiteSnapshotAsync(Guid clientId, Guid siteId, DateTimeOffset lookbackSince, CancellationToken ct = default)
        => Task.FromResult(Snapshot);
    public Task<IReadOnlyList<string>> GetLoggedInUserEmailsAsync(Guid clientId, Guid siteId, CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<string>>(LoggedInUserEmails);
    public Task<string?> GetUserEmailByIdAsync(Guid userId, CancellationToken ct = default)
        => Task.FromResult(EmailsByUserId.TryGetValue(userId, out var e) ? e : null);
    public Task<RoleUserContacts> GetRoleUserContactsAsync(Guid clientId, Guid siteId, AlertModule module, CancellationToken ct = default)
        => Task.FromResult(RoleContactsByScope.TryGetValue((clientId, siteId, module), out var c) ? c : RoleUserContacts.Empty);

    public static AdminEvaluationSnapshot EmptyAdminSnapshot() => new([], []);
}

public sealed class FakeRequestContextAccessor : IRequestContextAccessor
{
    public RequestContext? Current { get; set; }
    public RequestContext GetRequiredContext() => Current ?? throw new InvalidOperationException("No test RequestContext set.");
    public RequestContext? TryGetContext() => Current;
}

public sealed class AlertTestHarness : IDisposable
{
    public ServiceProvider Provider { get; }
    public AlertsDbContext Db { get; }
    public ISender Sender { get; }
    public IAlertEvaluationEngine Engine { get; }
    public IEscalationProcessor Escalation { get; }
    public FakeRealtimeDispatcher Realtime { get; } = new();
    public FakeNotificationSender Notifications { get; } = new();
    public FakeGateDataReader Gate { get; } = new();
    public FakeYardOpsDataReader YardOps { get; } = new();
    public FakeAdminDataReader Admin { get; } = new();
    public FakeRequestContextAccessor RequestContextAccessor { get; } = new();

    public Guid ClientId { get; } = Guid.NewGuid();
    public Guid SiteId { get; } = Guid.NewGuid();
    public Guid UserId { get; } = Guid.NewGuid();

    public AlertTestHarness(Microsoft.Extensions.Configuration.IConfiguration? configuration = null)
    {
        var services = new ServiceCollection();
        if (configuration is not null)
        {
            services.AddSingleton(configuration);
        }
        services.AddLogging(b => b.SetMinimumLevel(LogLevel.Warning));
        var dbName = $"cfs_alerts_test_{Guid.NewGuid():N}";
        services.AddDbContext<AlertsDbContext>(o => o.UseInMemoryDatabase(dbName));
        services.AddScoped<IAlertsDbContext>(sp => sp.GetRequiredService<AlertsDbContext>());
        services.AddSingleton<IAlertRealtimeDispatcher>(Realtime);
        services.AddSingleton<INotificationSender>(Notifications);
        services.AddSingleton<IGateDataReader>(Gate);
        services.AddSingleton<IYardOpsDataReader>(YardOps);
        services.AddSingleton<IAdminDataReader>(Admin);
        services.AddSingleton<IRequestContextAccessor>(RequestContextAccessor);
        services.AddApplication();

        Provider = services.BuildServiceProvider();
        Db = Provider.GetRequiredService<AlertsDbContext>();
        Sender = Provider.GetRequiredService<ISender>();
        Engine = Provider.GetRequiredService<IAlertEvaluationEngine>();
        Escalation = Provider.GetRequiredService<IEscalationProcessor>();
    }

    public void Dispose() => Provider.Dispose();
}
