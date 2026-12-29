using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CFS.YardOps.Application.Tasks;

internal static class OperatorIdentityResolver
{
    public static void AddAliasVariants(HashSet<string> target, string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return;
        }

        var trimmed = raw.Trim();
        if (Guid.TryParse(trimmed, out var parsed))
        {
            if (parsed == Guid.Empty)
            {
                return;
            }

            target.Add(parsed.ToString("D").ToUpperInvariant());
            target.Add(parsed.ToString("N").ToUpperInvariant());
            return;
        }

        target.Add(trimmed.ToUpperInvariant());
    }

    public static async Task<(YardOperator? Operator, HashSet<string> Aliases)> ResolveAliasesAsync(
        IYardOpsDbContext db,
        Guid clientId,
        Guid siteId,
        string? userId,
        string? userName,
        IReadOnlyList<string>? extraAliases,
        CancellationToken ct,
        IAdminUserAliasReader? adminUserAliasReader = null)
    {
        var seedSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        AddAliasVariants(seedSet, userId);
        AddAliasVariants(seedSet, userName);
        if (extraAliases is not null)
        {
            foreach (var alias in extraAliases)
            {
                AddAliasVariants(seedSet, alias);
            }
        }

        if (adminUserAliasReader is not null)
        {
            Guid.TryParse(userId, out var parsedUserGuid);
            var adminAliases = await adminUserAliasReader.GetUserAliasesAsync(parsedUserGuid, seedSet, ct);
            foreach (var adminAlias in adminAliases)
            {
                AddAliasVariants(seedSet, adminAlias);
            }
        }

        if (seedSet.Count == 0)
        {
            return (null, seedSet);
        }

        var resolvedSet = new HashSet<string>(seedSet, StringComparer.OrdinalIgnoreCase);

        var opQuery = db.Operators.AsNoTracking()
            .Where(x => (clientId == Guid.Empty || x.ClientId == clientId || x.ClientId == Guid.Empty)
                     && (siteId == Guid.Empty || x.SiteId == siteId || x.SiteId == Guid.Empty));

        var siteOperators = await opQuery.ToListAsync(ct);

        YardOperator? primaryOp = null;
        foreach (var op in siteOperators
            .OrderByDescending(x => x.ClientId == clientId && x.SiteId == siteId)
            .ThenByDescending(x => x.SiteId == siteId))
        {
            var opMatches =
                (op.Id != Guid.Empty && (seedSet.Contains(op.Id.ToString("D").ToUpperInvariant()) || seedSet.Contains(op.Id.ToString("N").ToUpperInvariant()))) ||
                (!string.IsNullOrWhiteSpace(op.OperatorId) && seedSet.Contains(op.OperatorId.Trim().ToUpperInvariant())) ||
                (!string.IsNullOrWhiteSpace(op.Name) && seedSet.Contains(op.Name.Trim().ToUpperInvariant()));

            if (!opMatches)
            {
                continue;
            }

            primaryOp ??= op;
            if (op.Id != Guid.Empty)
            {
                resolvedSet.Add(op.Id.ToString("D").ToUpperInvariant());
                resolvedSet.Add(op.Id.ToString("N").ToUpperInvariant());
            }

            AddAliasVariants(resolvedSet, op.OperatorId);
            AddAliasVariants(resolvedSet, op.Name);
        }

        var shifts = await db.OperatorShifts.AsNoTracking()
            .Where(x => (clientId == Guid.Empty || x.ClientId == clientId)
                     && (siteId == Guid.Empty || x.SiteId == siteId))
            .Select(x => new { x.UserId, x.OperatorId, x.OperatorName })
            .ToListAsync(ct);

        foreach (var shift in shifts)
        {
            var shiftMatches =
                (!string.IsNullOrWhiteSpace(shift.UserId) && IsMatch(resolvedSet, shift.UserId)) ||
                (!string.IsNullOrWhiteSpace(shift.OperatorId) && IsMatch(resolvedSet, shift.OperatorId)) ||
                (!string.IsNullOrWhiteSpace(shift.OperatorName) && IsMatch(resolvedSet, shift.OperatorName));

            if (!shiftMatches)
            {
                continue;
            }

            AddAliasVariants(resolvedSet, shift.UserId);
            AddAliasVariants(resolvedSet, shift.OperatorId);
            AddAliasVariants(resolvedSet, shift.OperatorName);
        }

        return (primaryOp, resolvedSet);
    }

    private static bool IsMatch(HashSet<string> set, string raw)
    {
        var trimmed = raw.Trim();
        if (Guid.TryParse(trimmed, out var parsed) && parsed != Guid.Empty)
        {
            return set.Contains(parsed.ToString("D").ToUpperInvariant()) ||
                   set.Contains(parsed.ToString("N").ToUpperInvariant());
        }

        return set.Contains(trimmed.ToUpperInvariant());
    }
}
