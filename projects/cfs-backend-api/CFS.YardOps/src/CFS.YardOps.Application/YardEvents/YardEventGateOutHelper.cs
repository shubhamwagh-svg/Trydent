using CFS.YardOps.Application.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CFS.YardOps.Application.YardEvents;

public static class YardEventGateOutHelper
{
    public static bool IsGatedOut(
        string? containerNumber,
        string? visitId,
        DateTimeOffset eventTimestamp,
        DateTimeOffset createdAt,
        GateOutStatusResult gateOutStatus)
    {
        if (!string.IsNullOrWhiteSpace(visitId))
        {
            var normVisitId = visitId.Trim().ToUpperInvariant();
            if (gateOutStatus.DepartedVisitIds.Contains(normVisitId))
            {
                return true;
            }
        }

        if (!string.IsNullOrWhiteSpace(containerNumber))
        {
            var effectiveEventTime = eventTimestamp != default ? eventTimestamp : createdAt;
            if (TryGetLatestGateOut(containerNumber, gateOutStatus.LatestGateOutByContainer, out var gateOutAt)
                && effectiveEventTime <= gateOutAt)
            {
                return true;
            }
        }

        return false;
    }

    public static async Task<bool> ResolveSingleEventGateOutAsync(
        IGateOutStatusReader? gateOutReader,
        Guid clientId,
        Guid siteId,
        string? containerNumber,
        string? visitId,
        DateTimeOffset eventTimestamp,
        DateTimeOffset createdAt,
        CancellationToken ct)
    {
        if (gateOutReader is null)
        {
            return false;
        }

        var hasContainer = !string.IsNullOrWhiteSpace(containerNumber) &&
                           !containerNumber.Trim().StartsWith("UNKNOWN", StringComparison.OrdinalIgnoreCase);
        var hasVisit = !string.IsNullOrWhiteSpace(visitId) &&
                       !visitId.Trim().StartsWith("UNKNOWN", StringComparison.OrdinalIgnoreCase);

        if (!hasContainer && !hasVisit)
        {
            return false;
        }

        var status = await gateOutReader.GetGateOutStatusAsync(
            clientId,
            siteId,
            hasContainer ? [containerNumber!] : [],
            hasVisit ? [visitId!] : [],
            ct);

        return IsGatedOut(containerNumber, visitId, eventTimestamp, createdAt, status);
    }

    public static async Task<int> BackfillExistingYardEventsAsync(
        IYardOpsDbContext db,
        IGateOutStatusReader gateOutReader,
        ILogger? logger = null,
        CancellationToken ct = default)
    {
        const int batchSize = 500;
        var lastId = Guid.Empty;
        var totalUpdated = 0;

        while (true)
        {
            var batch = await db.YardEvents
                .AsNoTracking()
                .Where(x => !x.IsGateOut && x.Id > lastId)
                .Where(x =>
                    (x.ContainerNumber != null &&
                     x.ContainerNumber.Trim() != "" &&
                     !x.ContainerNumber.Trim().ToUpper().StartsWith("UNKNOWN"))
                    || (x.VisitId != null &&
                        x.VisitId.Trim() != "" &&
                        !x.VisitId.Trim().ToUpper().StartsWith("UNKNOWN")))
                .OrderBy(x => x.Id)
                .Take(batchSize)
                .Select(x => new
                {
                    x.Id,
                    x.ClientId,
                    x.SiteId,
                    x.ContainerNumber,
                    x.VisitId,
                    x.EventTimestamp,
                    x.CreatedAt
                })
                .ToListAsync(ct);

            if (batch.Count == 0)
            {
                break;
            }

            lastId = batch[^1].Id;
            var gatedOutIds = new List<Guid>();

            foreach (var tenantGroup in batch.GroupBy(x => (x.ClientId, x.SiteId)))
            {
                var containerNumbers = tenantGroup
                    .Select(x => x.ContainerNumber)
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .Select(x => x!)
                    .ToArray();

                var visitIds = tenantGroup
                    .Select(x => x.VisitId)
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .Select(x => x!)
                    .ToArray();

                var status = await gateOutReader.GetGateOutStatusAsync(
                    tenantGroup.Key.ClientId,
                    tenantGroup.Key.SiteId,
                    containerNumbers,
                    visitIds,
                    ct);

                foreach (var item in tenantGroup)
                {
                    if (IsGatedOut(item.ContainerNumber, item.VisitId, item.EventTimestamp, item.CreatedAt, status))
                    {
                        gatedOutIds.Add(item.Id);
                    }
                }
            }

            if (gatedOutIds.Count > 0)
            {
                var updated = await db.YardEvents
                    .Where(x => gatedOutIds.Contains(x.Id) && !x.IsGateOut)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.IsGateOut, true), ct);

                totalUpdated += updated;
            }

            if (batch.Count < batchSize)
            {
                break;
            }
        }

        if (totalUpdated > 0)
        {
            logger?.LogInformation("Backfilled is_gate_out = true for {Count} historical yard events.", totalUpdated);
        }

        return totalUpdated;
    }

    internal static bool TryGetLatestGateOut(
        string? containerNumber,
        IReadOnlyDictionary<string, DateTimeOffset> latestGateOutByContainer,
        out DateTimeOffset gateOutAt)
    {
        gateOutAt = default;
        if (string.IsNullOrWhiteSpace(containerNumber) || latestGateOutByContainer.Count == 0)
        {
            return false;
        }

        var trimmed = containerNumber.Trim().ToUpperInvariant();
        if (latestGateOutByContainer.TryGetValue(trimmed, out gateOutAt))
        {
            return true;
        }

        var compact = NormalizeContainerNo(trimmed);
        if (compact.Length == 0)
        {
            return false;
        }

        if (!string.Equals(compact, trimmed, StringComparison.Ordinal) &&
            latestGateOutByContainer.TryGetValue(compact, out gateOutAt))
        {
            return true;
        }

        var found = false;
        foreach (var kv in latestGateOutByContainer)
        {
            if (string.Equals(NormalizeContainerNo(kv.Key), compact, StringComparison.Ordinal) &&
                (!found || kv.Value > gateOutAt))
            {
                gateOutAt = kv.Value;
                found = true;
            }
        }

        return found;
    }

    internal static string NormalizeContainerNo(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? string.Empty
            : string.Concat(value.Where(c => !char.IsWhiteSpace(c))).ToUpperInvariant();
}
