using System.Collections.Concurrent;
using CFS.Alerts.Application.Abstractions;
using CFS.Alerts.Application.DTOs;
using CFS.Alerts.Domain.Enums;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace CFS.Alerts.Infrastructure.Readers;

/// <summary>
/// Verified read-only PostgreSQL reader against CFS.Admin (cfs_admin).
/// Table and column names match AdminDbContext verbatim ("AuditLogs", "Users").
/// </summary>
public sealed class AdminDataReader : IAdminDataReader, IAsyncDisposable, IDisposable
{
    private static readonly TimeSpan RoleContactsCacheTtl = TimeSpan.FromMinutes(3);

    private readonly NpgsqlDataSource? _dataSource;
    private readonly ILogger<AdminDataReader> _logger;
    private readonly ConcurrentDictionary<(Guid ClientId, Guid SiteId, AlertModule Module), (DateTimeOffset ExpiresAt, RoleUserContacts Contacts)> _roleContactsCache = new();

    public AdminDataReader(IConfiguration configuration, ILogger<AdminDataReader> logger)
    {
        _logger = logger;
        _dataSource = ConnectionStringResolver.CreateOptionalDataSource(configuration, "Admin", "cfs_admin", logger);
    }

    public async Task<ServiceProbeResult> CheckHealthAsync(CancellationToken ct = default)
    {
        if (_dataSource is null)
        {
            return new ServiceProbeResult("CFS.Admin", false, "Admin database connection string is not configured.");
        }

        try
        {
            await using var cmd = _dataSource.CreateCommand("SELECT 1;");
            await cmd.ExecuteScalarAsync(ct);
            return new ServiceProbeResult("CFS.Admin", true);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "CFS.Admin health probe failed.");
            return new ServiceProbeResult("CFS.Admin", false, ex.Message);
        }
    }

    public async Task<AdminEvaluationSnapshot> GetSiteSnapshotAsync(
        Guid clientId,
        Guid siteId,
        DateTimeOffset lookbackSince,
        CancellationToken ct = default)
    {
        if (_dataSource is null)
        {
            throw new InvalidOperationException("CFS.Admin data source is not configured.");
        }

        var logs = new List<AdminAuditLogSnapshot>();
        await using (var cmd = _dataSource.CreateCommand(@"
            SELECT ""Id"", ""ActorUserId"", ""Action"", ""EntityType"", ""EntityId"", ""ClientId"", ""SiteId"", ""Detail"", ""Timestamp""
            FROM public.""AuditLogs""
            WHERE ""Timestamp"" >= @since
              AND (""SiteId"" = @siteId OR ""ClientId"" = @clientId OR ""ClientId"" IS NULL)
            ORDER BY ""Timestamp"" DESC
            LIMIT 1000;"))
        {
            cmd.Parameters.AddWithValue("since", lookbackSince);
            cmd.Parameters.AddWithValue("clientId", clientId);
            cmd.Parameters.AddWithValue("siteId", siteId);

            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                logs.Add(new AdminAuditLogSnapshot(
                    r.GetInt64(0),
                    r.IsDBNull(1) ? null : r.GetGuid(1),
                    r.GetString(2),
                    r.GetString(3),
                    r.IsDBNull(4) ? null : r.GetString(4),
                    r.IsDBNull(5) ? null : r.GetGuid(5),
                    r.IsDBNull(6) ? null : r.GetGuid(6),
                    r.IsDBNull(7) ? null : r.GetString(7),
                    r.GetFieldValue<DateTimeOffset>(8)));
            }
        }

        var users = new List<AdminUserLockoutSnapshot>();
        await using (var cmd = _dataSource.CreateCommand(@"
            SELECT u.""Id"", u.""UserName"", u.""Email"", u.""FailedLoginCount"", u.""LockoutEnd""
            FROM public.""Users"" u
            WHERE (u.""FailedLoginCount"" > 0 OR (u.""LockoutEnd"" IS NOT NULL AND u.""LockoutEnd"" > NOW()))
            LIMIT 500;"))
        {
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                users.Add(new AdminUserLockoutSnapshot(
                    r.GetGuid(0),
                    r.GetString(1),
                    r.IsDBNull(2) ? null : r.GetString(2),
                    r.GetInt32(3),
                    r.IsDBNull(4) ? null : r.GetFieldValue<DateTimeOffset>(4)));
            }
        }

        return new AdminEvaluationSnapshot(logs, users);
    }

    public async Task<IReadOnlyList<string>> GetLoggedInUserEmailsAsync(Guid clientId, Guid siteId, CancellationToken ct = default)
    {
        if (_dataSource is null)
        {
            return [];
        }

        var emails = new List<string>();
        try
        {
            await using var cmd = _dataSource.CreateCommand(@"
                SELECT DISTINCT BTRIM(u.""Email"")
                FROM public.""Users"" u
                WHERE u.""IsActive"" = true
                  AND u.""Email"" IS NOT NULL
                  AND BTRIM(u.""Email"") <> ''
                  AND (
                      EXISTS (
                          SELECT 1
                          FROM public.""RefreshTokens"" rt
                          WHERE rt.""UserDatabaseId"" = u.""DatabaseId""
                            AND rt.""RevokedAt"" IS NULL
                            AND rt.""ExpiresAt"" > NOW()
                      )
                      OR (u.""LastLoginAt"" IS NOT NULL AND u.""LastLoginAt"" >= NOW() - INTERVAL '24 hours')
                  )
                  AND (
                      u.""IsSystemAdmin"" = true
                      OR EXISTS (
                          SELECT 1
                          FROM public.""UserSites"" us
                          INNER JOIN public.""Sites"" s ON s.""DatabaseId"" = us.""SiteDatabaseId""
                          WHERE us.""UserDatabaseId"" = u.""DatabaseId""
                            AND us.""IsActive"" = true
                            AND s.""Id"" = @siteId
                      )
                      OR EXISTS (
                          SELECT 1
                          FROM public.""UserClientRoles"" ucr
                          INNER JOIN public.""Clients"" c ON c.""DatabaseId"" = ucr.""ClientDatabaseId""
                          WHERE ucr.""UserDatabaseId"" = u.""DatabaseId""
                            AND ucr.""IsActive"" = true
                            AND c.""Id"" = @clientId
                      )
                  );");
            cmd.Parameters.AddWithValue("clientId", clientId);
            cmd.Parameters.AddWithValue("siteId", siteId);

            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                var email = r.GetString(0);
                if (Notifications.NotificationSender.IsDeliverableEmail(email))
                {
                    emails.Add(email);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to query logged-in user emails from CFS.Admin for site {SiteId}.", siteId);
        }

        return emails;
    }

    public async Task<string?> GetUserEmailByIdAsync(Guid userId, CancellationToken ct = default)
    {
        if (_dataSource is null || userId == Guid.Empty)
        {
            return null;
        }

        try
        {
            await using var cmd = _dataSource.CreateCommand(@"
                SELECT BTRIM(""Email"")
                FROM public.""Users""
                WHERE ""Id"" = @userId
                  AND ""IsActive"" = true
                  AND ""Email"" IS NOT NULL
                  AND BTRIM(""Email"") <> ''
                LIMIT 1;");
            cmd.Parameters.AddWithValue("userId", userId);

            var result = await cmd.ExecuteScalarAsync(ct) as string;
            return Notifications.NotificationSender.IsDeliverableEmail(result) ? result : null;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to look up email for user {UserId} from CFS.Admin.", userId);
            return null;
        }
    }

    public async Task<RoleUserContacts> GetRoleUserContactsAsync(Guid clientId, Guid siteId, AlertModule module, CancellationToken ct = default)
    {
        if (_dataSource is null)
        {
            return RoleUserContacts.Empty;
        }

        var now = DateTimeOffset.UtcNow;
        var cacheKey = (clientId, siteId, module);
        if (_roleContactsCache.TryGetValue(cacheKey, out var cached) && cached.ExpiresAt > now)
        {
            return cached.Contacts;
        }

        var likePatterns = GetPermissionPrefixes(module)
            .Select(p => p + "%")
            .ToArray();

        try
        {
            await using var cmd = _dataSource.CreateCommand(@"
                SELECT DISTINCT
                    COALESCE(NULLIF(BTRIM(u.""Email""), ''), NULLIF(BTRIM(u.""UserName""), '')) AS email,
                    NULLIF(BTRIM(u.""MobileNumber""), '') AS mobile
                FROM public.""Users"" u
                WHERE u.""IsActive"" = true
                  AND (
                      u.""IsSystemAdmin"" = true
                      OR EXISTS (
                          SELECT 1
                          FROM public.""UserSites"" us
                          INNER JOIN public.""Sites"" s ON s.""DatabaseId"" = us.""SiteDatabaseId""
                          INNER JOIN public.""Roles"" r ON r.""Id"" = us.""RoleId""
                          WHERE us.""UserDatabaseId"" = u.""DatabaseId""
                            AND us.""IsActive"" = true
                            AND s.""Id"" = @siteId
                            AND (
                                r.""FullAccess"" = true
                                OR EXISTS (
                                    SELECT 1
                                    FROM public.""RolePermissions"" rp
                                    INNER JOIN public.""Permissions"" p ON p.""Id"" = rp.""PermissionId""
                                    WHERE rp.""RoleId"" = r.""Id""
                                      AND p.""Code"" LIKE ANY(@likePatterns)
                                )
                            )
                      )
                      OR EXISTS (
                          SELECT 1
                          FROM public.""UserClientRoles"" ucr
                          INNER JOIN public.""Clients"" c ON c.""DatabaseId"" = ucr.""ClientDatabaseId""
                          INNER JOIN public.""Roles"" r ON r.""Id"" = ucr.""RoleId""
                          WHERE ucr.""UserDatabaseId"" = u.""DatabaseId""
                            AND ucr.""IsActive"" = true
                            AND c.""Id"" = @clientId
                            AND (
                                r.""FullAccess"" = true
                                OR EXISTS (
                                    SELECT 1
                                    FROM public.""RolePermissions"" rp
                                    INNER JOIN public.""Permissions"" p ON p.""Id"" = rp.""PermissionId""
                                    WHERE rp.""RoleId"" = r.""Id""
                                      AND p.""Code"" LIKE ANY(@likePatterns)
                                )
                            )
                      )
                  );");
            cmd.Parameters.AddWithValue("clientId", clientId);
            cmd.Parameters.AddWithValue("siteId", siteId);
            cmd.Parameters.AddWithValue("likePatterns", likePatterns);

            var emails = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var mobiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                if (!r.IsDBNull(0))
                {
                    var email = r.GetString(0).Trim();
                    if (Notifications.NotificationSender.IsDeliverableEmail(email))
                    {
                        emails.Add(email);
                    }
                }

                if (!r.IsDBNull(1))
                {
                    var mobile = r.GetString(1).Trim();
                    if (!string.IsNullOrWhiteSpace(mobile))
                    {
                        mobiles.Add(mobile);
                    }
                }
            }

            var contacts = new RoleUserContacts(emails.ToList(), mobiles.ToList());
            _roleContactsCache[cacheKey] = (now.Add(RoleContactsCacheTtl), contacts);
            return contacts;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to query role user contacts from CFS.Admin for site {SiteId} and module {Module}.", siteId, module);
            return RoleUserContacts.Empty;
        }
    }

    internal static IReadOnlyList<string> GetPermissionPrefixes(AlertModule module) => module switch
    {
        AlertModule.GATE_IN or AlertModule.GATE_OUT => ["gate-events."],
        AlertModule.TASKS => ["tasks."],
        AlertModule.YARD => ["yard-maps."],
        AlertModule.INVENTORY => ["yard-inventory."],
        AlertModule.OPERATOR => ["spot-requests."],
        AlertModule.HOLDS => ["customs."],
        AlertModule.DEVICES => ["site-settings."],
        AlertModule.SECURITY => ["site-users.", "site-roles."],
        _ => []
    };

    public ValueTask DisposeAsync() => _dataSource is not null ? _dataSource.DisposeAsync() : ValueTask.CompletedTask;
    public void Dispose() => _dataSource?.Dispose();
}
