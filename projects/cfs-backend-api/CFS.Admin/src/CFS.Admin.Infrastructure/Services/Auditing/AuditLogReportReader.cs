using CFS.Admin.Application.Abstractions;
using CFS.Admin.Application.Auditing;
using Microsoft.EntityFrameworkCore;

namespace CFS.Admin.Infrastructure;

public sealed class AuditLogReportReader(AdminDbContext db) : IAuditLogReportReader
{
    private static readonly HashSet<string> LoginActions = new(StringComparer.OrdinalIgnoreCase)
    {
        "LoginSucceeded",
        "LoginFailed",
        "LogoutAllSessions",
        "Logout",
        "PasswordChanged",
        "PasswordReset",
        "ForgotPassword",
        "TokenRefreshed",
        "TokenExpired",
        "ContextSelected"
    };

    private static readonly HashSet<string> UserRoleEntityTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "User",
        "Role",
        "Permission",
        "UserSite",
        "UserClientRole",
        "Site",
        "Client"
    };

    public async Task<AuditLogPagedResponse> GetAuditLogsPagedAsync(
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
        var query = db.AuditLogs.AsNoTracking();

        if (from.HasValue)
        {
            query = query.Where(x => x.Timestamp >= from.Value);
        }

        if (to.HasValue)
        {
            query = query.Where(x => x.Timestamp < to.Value);
        }

        var normalizedCat = category?.Trim().ToLowerInvariant();
        if (normalizedCat is "login" or "auth" or "user-activity")
        {
            var loginList = LoginActions.ToArray();
            query = query.Where(x => loginList.Contains(x.Action));
        }
        else if (normalizedCat is "users-roles" or "users_roles" or "user-role-changes" or "roles" or "users")
        {
            var loginList = LoginActions.ToArray();
            var entityList = UserRoleEntityTypes.ToArray();
            query = query.Where(x => !loginList.Contains(x.Action) && entityList.Contains(x.EntityType));
        }

        if (siteId.HasValue || clientId.HasValue || !isSystemAdmin)
        {
            var scopedUserIds = new HashSet<Guid>();
            if (siteId.HasValue)
            {
                var siteUsers = await db.UserSites.AsNoTracking()
                    .Where(us => us.IsActive && us.Site.Id == siteId.Value)
                    .Select(us => us.User.Id)
                    .Distinct()
                    .ToListAsync(ct);
                foreach (var uid in siteUsers) scopedUserIds.Add(uid);
            }

            if (clientId.HasValue)
            {
                var clientUsers = await db.UserClientRoles.AsNoTracking()
                    .Where(ucr => ucr.IsActive && ucr.Client.Id == clientId.Value)
                    .Select(ucr => ucr.User.Id)
                    .Distinct()
                    .ToListAsync(ct);
                foreach (var uid in clientUsers) scopedUserIds.Add(uid);

                if (!siteId.HasValue)
                {
                    var siteUsersInClient = await db.UserSites.AsNoTracking()
                        .Where(us => us.IsActive && us.Site.Client.Id == clientId.Value)
                        .Select(us => us.User.Id)
                        .Distinct()
                        .ToListAsync(ct);
                    foreach (var uid in siteUsersInClient) scopedUserIds.Add(uid);
                }
            }

            var scopedUserIdStrings = scopedUserIds.Select(x => x.ToString()).ToList();
            var isUsersRolesCategory = normalizedCat is "users-roles" or "users_roles" or "user-role-changes" or "roles" or "users";

            if (siteId.HasValue)
            {
                query = query.Where(x =>
                    x.SiteId == siteId.Value ||
                    (x.SiteId == null
                     && (!clientId.HasValue || x.ClientId == clientId.Value || x.ClientId == null)
                     && ((x.ActorUserId.HasValue && scopedUserIds.Contains(x.ActorUserId.Value))
                         || (x.EntityType == "User" && x.EntityId != null && scopedUserIdStrings.Contains(x.EntityId))
                         || (isUsersRolesCategory && x.EntityType == "Role"))));
            }
            else if (clientId.HasValue)
            {
                query = query.Where(x =>
                    x.ClientId == clientId.Value ||
                    (x.ClientId == null
                     && ((x.ActorUserId.HasValue && scopedUserIds.Contains(x.ActorUserId.Value))
                         || (x.EntityType == "User" && x.EntityId != null && scopedUserIdStrings.Contains(x.EntityId)))));
            }
        }

        // Materialize candidate logs ordered newest first to resolve names cleanly and support search across all pages
        var rawLogs = await query
            .OrderByDescending(x => x.Timestamp)
            .ThenByDescending(x => x.Id)
            .Take(5000)
            .ToListAsync(ct);

        if (rawLogs.Count == 0)
        {
            return new AuditLogPagedResponse([], page, pageSize, 0, 0);
        }

        var userGuids = new HashSet<Guid>();
        var roleIds = new HashSet<int>();
        var siteGuids = new HashSet<Guid>();

        foreach (var l in rawLogs)
        {
            if (l.ActorUserId.HasValue) userGuids.Add(l.ActorUserId.Value);
            if (l.SiteId.HasValue) siteGuids.Add(l.SiteId.Value);
            if (Guid.TryParse(l.EntityId, out var targetGuid))
            {
                if (string.Equals(l.EntityType, "User", StringComparison.OrdinalIgnoreCase)) userGuids.Add(targetGuid);
                else if (string.Equals(l.EntityType, "Site", StringComparison.OrdinalIgnoreCase)) siteGuids.Add(targetGuid);
            }
            else if (int.TryParse(l.EntityId, out var roleId)
                && string.Equals(l.EntityType, "Role", StringComparison.OrdinalIgnoreCase))
            {
                roleIds.Add(roleId);
            }
        }

        var userNames = userGuids.Count > 0
            ? await db.Users.AsNoTracking()
                .Where(u => userGuids.Contains(u.Id))
                .Select(u => new
                {
                    u.Id,
                    FullName = (u.FirstName + " " + u.LastName).Trim(),
                    u.UserName,
                    u.Email
                })
                .ToDictionaryAsync(
                    x => x.Id,
                    x => !string.IsNullOrWhiteSpace(x.FullName) ? x.FullName : (x.UserName ?? x.Email ?? x.Id.ToString()),
                    ct)
            : new Dictionary<Guid, string>();

        var roleNames = roleIds.Count > 0
            ? await db.Roles.AsNoTracking()
                .Where(r => roleIds.Contains(r.Id))
                .ToDictionaryAsync(r => r.Id, r => !string.IsNullOrWhiteSpace(r.DisplayName) ? r.DisplayName : r.Name, ct)
            : new Dictionary<int, string>();

        var siteNames = siteGuids.Count > 0
            ? await db.Sites.AsNoTracking()
                .Where(s => siteGuids.Contains(s.Id))
                .ToDictionaryAsync(s => s.Id, s => !string.IsNullOrWhiteSpace(s.Name) ? s.Name : s.Code, ct)
            : new Dictionary<Guid, string>();

        var mapped = rawLogs.Select(l => MapToItemDto(l, userNames, roleNames, siteNames));

        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            mapped = mapped.Where(item =>
                (item.User?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (item.By?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                item.Action.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                (item.Ip?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (item.Device?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (item.Item?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                item.Detail.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                (item.EntityId?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false));
        }

        var list = mapped.ToList();
        var totalCount = list.Count;
        var totalPages = totalCount == 0 ? 0 : (int)Math.Ceiling(totalCount / (double)pageSize);
        var paged = list.Skip((page - 1) * pageSize).Take(pageSize).ToList();

        return new AuditLogPagedResponse(paged, page, pageSize, totalCount, totalPages);
    }

    private static AdminAuditLogItemDto MapToItemDto(
        Domain.AuditLog log,
        IReadOnlyDictionary<Guid, string> userNames,
        IReadOnlyDictionary<int, string> roleNames,
        IReadOnlyDictionary<Guid, string> siteNames)
    {
        var actorName = log.ActorUserId.HasValue && userNames.TryGetValue(log.ActorUserId.Value, out var resolvedActor)
            ? resolvedActor
            : (log.ActorUserId?.ToString() ?? "System");

        string? targetItem = null;
        if (Guid.TryParse(log.EntityId, out var targetGuid))
        {
            if (string.Equals(log.EntityType, "User", StringComparison.OrdinalIgnoreCase)
                && userNames.TryGetValue(targetGuid, out var uName))
            {
                targetItem = uName;
            }
            else if (string.Equals(log.EntityType, "Site", StringComparison.OrdinalIgnoreCase)
                && siteNames.TryGetValue(targetGuid, out var sName))
            {
                targetItem = sName;
            }
        }
        else if (int.TryParse(log.EntityId, out var rId)
            && string.Equals(log.EntityType, "Role", StringComparison.OrdinalIgnoreCase)
            && roleNames.TryGetValue(rId, out var rName))
        {
            targetItem = rName;
        }

        if (string.IsNullOrWhiteSpace(targetItem))
        {
            targetItem = !string.IsNullOrWhiteSpace(log.EntityId) ? $"{log.EntityType}: {log.EntityId}" : log.EntityType;
        }

        var actionCode = NormalizeActionCode(log.Action);
        var siteLabel = log.SiteId.HasValue && siteNames.TryGetValue(log.SiteId.Value, out var sn) ? sn : null;
        var detail = !string.IsNullOrWhiteSpace(log.Detail)
            ? log.Detail!
            : BuildDefaultDetail(actionCode, targetItem, siteLabel);

        if (string.Equals(actionCode, "SITE_ROLE_ASSIGNED", StringComparison.OrdinalIgnoreCase)
            || string.Equals(actionCode, "SITE_ROLE_REMOVED", StringComparison.OrdinalIgnoreCase)
            || string.Equals(actionCode, "CLIENT_ROLE_ASSIGNED", StringComparison.OrdinalIgnoreCase)
            || string.Equals(actionCode, "CLIENT_ROLE_REMOVED", StringComparison.OrdinalIgnoreCase))
        {
            if (!string.IsNullOrWhiteSpace(log.Detail) && !targetItem.Contains('('))
            {
                targetItem = $"{targetItem} ({log.Detail})";
            }
        }

        return new AdminAuditLogItemDto(
            Id: $"log-{log.Id}",
            At: log.Timestamp,
            User: actorName,
            By: actorName,
            Action: actionCode,
            Ip: log.IpAddress,
            Device: FormatUserAgent(log.UserAgent),
            Item: targetItem,
            Detail: detail,
            EntityType: log.EntityType,
            EntityId: log.EntityId);
    }

    private static string NormalizeActionCode(string action)
    {
        if (string.IsNullOrWhiteSpace(action)) return string.Empty;
        if (string.Equals(action, "LogoutAllSessions", StringComparison.OrdinalIgnoreCase)) return "LOGOUT";
        if (action.Contains('_')) return action.Trim().ToUpperInvariant();

        var sb = new System.Text.StringBuilder(action.Length + 6);
        for (var i = 0; i < action.Length; i++)
        {
            var c = action[i];
            if (i > 0 && char.IsUpper(c) && !char.IsUpper(action[i - 1]))
            {
                sb.Append('_');
            }
            sb.Append(char.ToUpperInvariant(c));
        }
        return sb.ToString();
    }

    private static string BuildDefaultDetail(string actionCode, string targetItem, string? siteLabel) => actionCode switch
    {
        "LOGIN_SUCCEEDED" => siteLabel is not null ? $"Signed in to Site {siteLabel}" : "Signed in",
        "LOGIN_FAILED" => "Failed login attempt",
        "LOGOUT" => "Signed out / sessions revoked",
        "PASSWORD_CHANGED" => "Password updated",
        "CONTEXT_SELECTED" => siteLabel is not null ? $"Switched context to Site {siteLabel}" : $"Switched context ({targetItem})",
        _ => $"{actionCode} on {targetItem}"
    };

    private static string? FormatUserAgent(string? ua)
    {
        if (string.IsNullOrWhiteSpace(ua)) return null;
        var trimmed = ua.Trim();
        if (trimmed.Length <= 100) return trimmed;
        return trimmed[..100];
    }
}

