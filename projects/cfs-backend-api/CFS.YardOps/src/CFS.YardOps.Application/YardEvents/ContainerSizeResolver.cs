using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace CFS.YardOps.Application.YardEvents;

public sealed record ResolvedYardEventSize(
    ContainerSize Size,
    string Source,
    bool OverrodePayloadSize,
    string? ReportedPayloadSize);

public interface IContainerSizeResolver
{
    Task<ResolvedYardEventSize> ResolveForYardEventAsync(
        Guid clientId,
        Guid siteId,
        string containerNumber,
        string? reportedPayloadSize,
        Guid? excludePlacementId = null,
        CancellationToken ct = default);
}

public sealed class ContainerSizeResolver(
    IYardOpsDbContext db,
    IGateContainerSizeReader? gateReader = null) : IContainerSizeResolver
{
    public async Task<ResolvedYardEventSize> ResolveForYardEventAsync(
        Guid clientId,
        Guid siteId,
        string containerNumber,
        string? reportedPayloadSize,
        Guid? excludePlacementId = null,
        CancellationToken ct = default)
    {
        var normContainer = containerNumber?.Trim().ToUpperInvariant() ?? string.Empty;
        var hasPayloadSize = TryParseSize(reportedPayloadSize, out var parsedPayloadSize);

        if (!string.IsNullOrWhiteSpace(normContainer) &&
            !string.Equals(normContainer, "UNKNOWN", StringComparison.OrdinalIgnoreCase))
        {
            // 1. Authoritative Gate source (GatePass -> VisitContainer -> Visit) always wins
            if (gateReader is not null)
            {
                var gateMatch = await gateReader.GetAuthoritativeSizeAsync(clientId, siteId, normContainer, ct);
                if (gateMatch is not null && TryParseSize(gateMatch.RawSize, out var gateSize))
                {
                    return new ResolvedYardEventSize(
                        gateSize,
                        gateMatch.Source,
                        OverrodePayloadSize: !hasPayloadSize || parsedPayloadSize != gateSize,
                        ReportedPayloadSize: reportedPayloadSize);
                }
            }

            // 2. Fallback to YardTask metadata (ContainerSize or IsoCode)
            var taskCandidates = await db.Tasks
                .AsNoTracking()
                .Where(x => !x.IsDeleted
                         && (clientId == Guid.Empty || x.ClientId == clientId)
                         && (siteId == Guid.Empty || x.SiteId == siteId)
                         && x.ContainerNo.ToUpper() == normContainer
                         && ((!string.IsNullOrEmpty(x.ContainerSize)) || (!string.IsNullOrEmpty(x.IsoCode))))
                .OrderByDescending(x => x.UpdatedAt)
                .ThenByDescending(x => x.CreatedAt)
                .Select(x => new { x.ContainerSize, x.IsoCode })
                .Take(5)
                .ToListAsync(ct);

            foreach (var t in taskCandidates)
            {
                if (TryParseSize(t.ContainerSize, out var taskSize) ||
                    TryParseSize(t.IsoCode, out taskSize))
                {
                    return new ResolvedYardEventSize(
                        taskSize,
                        "YARD_TASK",
                        OverrodePayloadSize: !hasPayloadSize || parsedPayloadSize != taskSize,
                        ReportedPayloadSize: reportedPayloadSize);
                }
            }

            // 3. Fallback to active or prior ContainerPlacement in yard
            var placementSize = await db.ContainerPlacements
                .AsNoTracking()
                .Where(x => (clientId == Guid.Empty || x.ClientId == clientId)
                         && (siteId == Guid.Empty || x.SiteId == siteId)
                         && (!excludePlacementId.HasValue || x.Id != excludePlacementId.Value)
                         && x.ContainerNumber.ToUpper() == normContainer)
                .OrderBy(x => x.RemovedAt == null ? 0 : 1)
                .ThenByDescending(x => x.PlacedAt)
                .Select(x => (ContainerSize?)x.Size)
                .FirstOrDefaultAsync(ct);

            if (placementSize.HasValue)
            {
                return new ResolvedYardEventSize(
                    placementSize.Value,
                    "CONTAINER_PLACEMENT",
                    OverrodePayloadSize: !hasPayloadSize || parsedPayloadSize != placementSize.Value,
                    ReportedPayloadSize: reportedPayloadSize);
            }
        }

        // 4. Final fallback for ad-hoc/unknown containers with no Gate, Task, or Placement record
        if (hasPayloadSize)
        {
            return new ResolvedYardEventSize(parsedPayloadSize, "EVENT_PAYLOAD", false, reportedPayloadSize);
        }

        return new ResolvedYardEventSize(ContainerSize.Ft20, "DEFAULT", !string.IsNullOrWhiteSpace(reportedPayloadSize), reportedPayloadSize);
    }

    public static bool TryParseSize(string? raw, out ContainerSize size)
    {
        size = ContainerSize.Ft20;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        var trimmed = raw.Trim().ToUpperInvariant();
        if (trimmed.Contains("45") || trimmed.Contains("40"))
        {
            size = ContainerSize.Ft40;
            return true;
        }

        if (trimmed.Contains("20"))
        {
            size = ContainerSize.Ft20;
            return true;
        }

        // ISO 6346 4-character container size/type codes (e.g. 22G1, 42G1, 45G1, L5G1)
        if (trimmed.Length == 4 && char.IsLetterOrDigit(trimmed[0]) && char.IsLetterOrDigit(trimmed[1]))
        {
            if (trimmed[0] == '2')
            {
                size = ContainerSize.Ft20;
                return true;
            }

            if (trimmed[0] is '4' or 'L')
            {
                size = ContainerSize.Ft40;
                return true;
            }
        }

        return false;
    }
}
