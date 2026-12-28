using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CFS.YardOps.Application.YardEvents;

internal sealed record ResolvedMachineInfo(string? MachineId, string? AssignedOperator);

/// <summary>
/// Resolves user identity and yard machine/equipment attribution consistently across event ingestion,
/// event updates, and task completion synchronization.
/// </summary>
internal static class YardEventMetadataHelper
{
    public static async Task<ResolvedMachineInfo> ResolveMachineInfoAsync(
        IYardOpsDbContext db,
        Guid clientId,
        Guid siteId,
        string? explicitMachineId,
        string? deviceId,
        CancellationToken ct)
    {
        var candidate = NormalizeOptional(explicitMachineId) ?? NormalizeOptional(deviceId);
        if (candidate is null)
        {
            return new ResolvedMachineInfo(null, null);
        }

        var normalizedCandidate = candidate.ToUpperInvariant();
        var equipment = await db.Equipment
            .AsNoTracking()
            .Where(x => x.ClientId == clientId
                     && x.SiteId == siteId
                     && (x.EquipmentId.ToUpper() == normalizedCandidate
                         || (x.SerialNumber != null && x.SerialNumber.ToUpper() == normalizedCandidate)))
            .Select(x => new { x.EquipmentId, x.AssignedOperator })
            .FirstOrDefaultAsync(ct);

        return new ResolvedMachineInfo(
            equipment?.EquipmentId ?? candidate,
            NormalizeOptional(equipment?.AssignedOperator));
    }

    public static Guid? ResolveUserId(RequestContext ctx)
        => ctx.UserId == Guid.Empty ? null : ctx.UserId;

    public static string? ResolveActorName(RequestContext ctx, string? assignedOperator = null)
        => NormalizeOptional(ctx.UserName)
            ?? NormalizeOptional(assignedOperator)
            ?? (ctx.UserId != Guid.Empty ? ctx.UserId.ToString("D") : null);

    public static string? ResolveCompletedBy(YardEvent ev, YardTask task)
        => NormalizeOptional(ev.UpdatedBy)
            ?? NormalizeOptional(ev.CreatedBy)
            ?? NormalizeOptional(task.OperatorName)
            ?? NormalizeOptional(ev.MachineId)
            ?? NormalizeOptional(ev.DeviceId);

    public static string? NormalizeOptional(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
