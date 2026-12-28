using CFS.Alerts.Application.DTOs;
using CFS.Alerts.Domain.Enums;

namespace CFS.Alerts.Application.Abstractions;

public sealed record RoleUserContacts(
    IReadOnlyList<string> Emails,
    IReadOnlyList<string> MobileNumbers)
{
    public static readonly RoleUserContacts Empty = new([], []);
}

/// <summary>
/// Read-only snapshot reader against CFS.Gate (cfs_gate PostgreSQL database).
/// </summary>
public interface IGateDataReader
{
    Task<ServiceProbeResult> CheckHealthAsync(CancellationToken ct = default);
    Task<IReadOnlyList<TenantSiteScope>> GetActiveTenantsAsync(CancellationToken ct = default);
    Task<GateEvaluationSnapshot> GetSiteSnapshotAsync(Guid clientId, Guid siteId, DateTimeOffset lookbackSince, CancellationToken ct = default);
}

/// <summary>
/// Read-only snapshot reader against CFS.YardOps (cfs_yardops PostgreSQL database).
/// </summary>
public interface IYardOpsDataReader
{
    Task<ServiceProbeResult> CheckHealthAsync(CancellationToken ct = default);
    Task<YardOpsEvaluationSnapshot> GetSiteSnapshotAsync(Guid clientId, Guid siteId, DateTimeOffset lookbackSince, CancellationToken ct = default);
}

/// <summary>
/// Read-only snapshot reader against CFS.Admin (cfs_admin PostgreSQL database).
/// </summary>
public interface IAdminDataReader
{
    Task<ServiceProbeResult> CheckHealthAsync(CancellationToken ct = default);
    Task<AdminEvaluationSnapshot> GetSiteSnapshotAsync(Guid clientId, Guid siteId, DateTimeOffset lookbackSince, CancellationToken ct = default);
    Task<IReadOnlyList<string>> GetLoggedInUserEmailsAsync(Guid clientId, Guid siteId, CancellationToken ct = default);
    Task<string?> GetUserEmailByIdAsync(Guid userId, CancellationToken ct = default);
    Task<RoleUserContacts> GetRoleUserContactsAsync(Guid clientId, Guid siteId, AlertModule module, CancellationToken ct = default);
}
