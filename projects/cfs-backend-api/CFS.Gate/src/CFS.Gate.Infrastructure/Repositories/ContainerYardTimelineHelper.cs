using CFS.Gate.Application.Common.Utils;
using CFS.Gate.Application.Inventory.Models;
using CFS.Gate.Domain.Entities.Inventory;
using CFS.Gate.Domain.Enums;
using CFS.Gate.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace CFS.Gate.Infrastructure.Repositories;

internal sealed record ActiveYardContainerSnapshot(
    string ContainerNo,
    DateTimeOffset GateInAt,
    string Cargo,
    bool Hazardous);

internal sealed record TimelineStep(
    DateTimeOffset Timestamp,
    bool IsGateIn,
    string Cargo,
    bool Hazardous);

internal static class ContainerYardTimelineHelper
{
    public static async Task<Dictionary<string, List<TimelineStep>>> LoadTimelinesAsync(
        GateDbContext db,
        Guid clientId,
        Guid siteId,
        IReadOnlyList<InventoryContainer>? inMemoryContainers,
        CancellationToken ct)
    {
        var visits = await db.Visits
            .AsNoTracking()
            .Where(v => v.ClientId == clientId && v.SiteId == siteId)
            .Select(v => new
            {
                v.Id,
                v.ContainerNumber,
                v.ArrivedAt,
                v.DepartedAt,
                Containers = v.Containers.Select(c => new
                {
                    c.ContainerNumber,
                    c.Hazardous,
                    c.GateType,
                    c.ImportType
                }).ToList()
            })
            .ToListAsync(ct);

        var gateEvents = await db.GateEvents
            .AsNoTracking()
            .Where(e => e.ClientId == clientId && e.SiteId == siteId)
            .Select(e => new
            {
                e.Id,
                e.VisitId,
                e.EventType,
                e.CapturedAt,
                e.DetectedContainerNumber,
                Containers = e.Containers.Select(c => c.DetectedContainerNumber).ToList()
            })
            .ToListAsync(ct);

        var visitById = visits.ToDictionary(v => v.Id);
        var seenVisitTypePairs = new HashSet<(Guid VisitId, bool IsGateIn, string ContainerNo)>();
        var rawTimelines = new Dictionary<string, List<TimelineStep>>(StringComparer.OrdinalIgnoreCase);

        void AddStep(string containerNo, DateTimeOffset ts, bool isGateIn, string cargo, bool hazardous)
        {
            if (!rawTimelines.TryGetValue(containerNo, out var list))
            {
                list = [];
                rawTimelines[containerNo] = list;
            }
            list.Add(new TimelineStep(ts, isGateIn, cargo, hazardous));
        }

        foreach (var ev in gateEvents)
        {
            var isGateIn = ev.EventType == GateEventType.GateIn;
            var eventContainers = ev.Containers.Count > 0
                ? ev.Containers
                : [ev.DetectedContainerNumber];

            visitById.TryGetValue(ev.VisitId, out var visit);

            foreach (var rawNo in eventContainers)
            {
                var cleanNo = NormalizeContainerNo(rawNo);
                if (string.IsNullOrWhiteSpace(cleanNo) || IsPlaceholder(cleanNo))
                {
                    continue;
                }

                var vc = visit?.Containers.FirstOrDefault(c =>
                    string.Equals(NormalizeContainerNo(c.ContainerNumber), cleanNo, StringComparison.OrdinalIgnoreCase));

                var cargo = ResolveCargo(vc?.GateType, vc?.ImportType, null);
                var hazardous = vc?.Hazardous ?? false;

                seenVisitTypePairs.Add((ev.VisitId, isGateIn, cleanNo));
                AddStep(cleanNo, ev.CapturedAt, isGateIn, cargo, hazardous);
            }
        }

        // Synthesize arrival/departure from Visits when legacy/imported visits lack explicit GateEvent rows.
        foreach (var v in visits)
        {
            var containerSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var primary = NormalizeContainerNo(v.ContainerNumber);
            if (!string.IsNullOrWhiteSpace(primary) && !IsPlaceholder(primary))
            {
                containerSet.Add(primary);
            }

            foreach (var vc in v.Containers)
            {
                var cNo = NormalizeContainerNo(vc.ContainerNumber);
                if (!string.IsNullOrWhiteSpace(cNo) && !IsPlaceholder(cNo))
                {
                    containerSet.Add(cNo);
                }
            }

            foreach (var cleanNo in containerSet)
            {
                var vc = v.Containers.FirstOrDefault(c =>
                    string.Equals(NormalizeContainerNo(c.ContainerNumber), cleanNo, StringComparison.OrdinalIgnoreCase));
                var cargo = ResolveCargo(vc?.GateType, vc?.ImportType, null);
                var hazardous = vc?.Hazardous ?? false;

                if (v.ArrivedAt.HasValue && !seenVisitTypePairs.Contains((v.Id, true, cleanNo)))
                {
                    AddStep(cleanNo, v.ArrivedAt.Value, true, cargo, hazardous);
                }

                if (v.DepartedAt.HasValue && !seenVisitTypePairs.Contains((v.Id, false, cleanNo)))
                {
                    AddStep(cleanNo, v.DepartedAt.Value, false, cargo, hazardous);
                }
            }
        }

        // Overlay metadata (and include manually added containers) from inventory_containers.
        var inventoryRows = new List<InventoryContainer>();
        try
        {
            inventoryRows = await db.InventoryContainers
                .AsNoTracking()
                .Where(c => c.ClientId == clientId && c.SiteId == siteId)
                .ToListAsync(ct);
        }
        catch
        {
            // Inventory table might not exist yet on fresh DB; rely on visits/events + optional in-memory rows.
        }

        if (inMemoryContainers is { Count: > 0 })
        {
            inventoryRows.AddRange(inMemoryContainers.Where(c => c.ClientId == clientId && c.SiteId == siteId));
        }

        foreach (var inv in inventoryRows)
        {
            var cleanNo = NormalizeContainerNo(inv.ContainerNo);
            if (string.IsNullOrWhiteSpace(cleanNo) || IsPlaceholder(cleanNo))
            {
                continue;
            }

            var cargo = ResolveCargo(inv.CargoType, null, inv.FullEmpty);
            if (rawTimelines.TryGetValue(cleanNo, out var existingSteps) && existingSteps.Count > 0)
            {
                for (var i = 0; i < existingSteps.Count; i++)
                {
                    existingSteps[i] = existingSteps[i] with
                    {
                        Cargo = cargo,
                        Hazardous = existingSteps[i].Hazardous || inv.Hazardous
                    };
                }
            }
            else
            {
                var gateInAt = inv.GateInAt ?? inv.UpdatedAt;
                AddStep(cleanNo, gateInAt, true, cargo, inv.Hazardous);
                if (inv.GateOutAt.HasValue)
                {
                    AddStep(cleanNo, inv.GateOutAt.Value, false, cargo, inv.Hazardous);
                }
            }
        }

        foreach (var list in rawTimelines.Values)
        {
            list.Sort((a, b) =>
            {
                var cmp = a.Timestamp.CompareTo(b.Timestamp);
                if (cmp != 0) return cmp;
                // GateIn sorts before GateOut at identical timestamp so GateOut is treated as latest.
                return a.IsGateIn == b.IsGateIn ? 0 : (a.IsGateIn ? -1 : 1);
            });
        }

        return rawTimelines;
    }

    public static List<ActiveYardContainerSnapshot> GetInYardAt(
        Dictionary<string, List<TimelineStep>> timelines,
        DateTimeOffset snapshotAt)
    {
        var active = new List<ActiveYardContainerSnapshot>();

        foreach (var (containerNo, steps) in timelines)
        {
            DateTimeOffset? currentRunInAt = null;
            string currentCargo = "Import";
            bool currentHazardous = false;

            foreach (var step in steps)
            {
                if (step.Timestamp > snapshotAt)
                {
                    break;
                }

                if (step.IsGateIn)
                {
                    if (!currentRunInAt.HasValue)
                    {
                        currentRunInAt = step.Timestamp;
                    }
                    currentCargo = step.Cargo;
                    currentHazardous = step.Hazardous;
                }
                else
                {
                    currentRunInAt = null;
                }
            }

            if (currentRunInAt.HasValue)
            {
                active.Add(new ActiveYardContainerSnapshot(
                    containerNo,
                    currentRunInAt.Value,
                    currentCargo,
                    currentHazardous));
            }
        }

        return active;
    }

    public static int CountInYardAt(
        Dictionary<string, List<TimelineStep>> timelines,
        DateTimeOffset snapshotAt)
    {
        var count = 0;

        foreach (var steps in timelines.Values)
        {
            var inYard = false;
            foreach (var step in steps)
            {
                if (step.Timestamp > snapshotAt)
                {
                    break;
                }

                inYard = step.IsGateIn;
            }

            if (inYard)
            {
                count++;
            }
        }

        return count;
    }

    public static YardSummaryDto BuildYardSummary(
        DateTimeOffset snapshotAt,
        TimeZoneInfo tzInfo,
        Dictionary<string, List<TimelineStep>> timelines)
    {
        var active = GetInYardAt(timelines, snapshotAt);
        var inYard = active.Count;

        var avgDwellDays = inYard > 0
            ? Math.Round(active.Average(c => Math.Max(0.0, (snapshotAt - c.GateInAt).TotalDays)), 1)
            : 0.0;

        int importCount = 0, exportCount = 0, emptyCount = 0;
        int hazardousImport = 0, hazardousExport = 0, hazardousEmpty = 0;

        foreach (var item in active)
        {
            switch (item.Cargo)
            {
                case "Empty":
                    emptyCount++;
                    if (item.Hazardous) hazardousEmpty++;
                    break;
                case "Export":
                    exportCount++;
                    if (item.Hazardous) hazardousExport++;
                    break;
                default:
                    importCount++;
                    if (item.Hazardous) hazardousImport++;
                    break;
            }
        }

        return new YardSummaryDto(
            At: TimeZoneResolver.FormatIsoWithOffset(snapshotAt, tzInfo),
            InYard: inYard,
            AvgDwell: new YardAvgDwellDto(avgDwellDays, "days"),
            ByCargo: new YardSummaryByCargoDto(
                Import: importCount,
                Export: exportCount,
                Empty: emptyCount,
                HazardousBreakdown: new InventoryHazardousByCargoDto(
                    hazardousImport,
                    hazardousExport,
                    hazardousEmpty)));
    }

    public static string NormalizeContainerNo(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        return new string(value.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
    }

    public static bool IsPlaceholder(string cleanNo) =>
        cleanNo.StartsWith("MSCU0000000", StringComparison.OrdinalIgnoreCase)
        || cleanNo.Contains("PENDING", StringComparison.OrdinalIgnoreCase)
        || cleanNo.Contains("UNKNOWN", StringComparison.OrdinalIgnoreCase)
        || cleanNo.Length < 4;

    private static string ResolveCargo(string? cargoOrGateType, string? importType, string? fullEmpty)
    {
        if (string.Equals(fullEmpty?.Trim(), "Empty", StringComparison.OrdinalIgnoreCase))
        {
            return "Empty";
        }

        var primary = cargoOrGateType?.Trim() ?? string.Empty;
        if (primary.Contains("empty", StringComparison.OrdinalIgnoreCase))
        {
            return "Empty";
        }
        if (primary.Contains("export", StringComparison.OrdinalIgnoreCase))
        {
            return "Export";
        }
        if (primary.Contains("import", StringComparison.OrdinalIgnoreCase))
        {
            return "Import";
        }

        var secondary = importType?.Trim() ?? string.Empty;
        if (secondary.Contains("empty", StringComparison.OrdinalIgnoreCase))
        {
            return "Empty";
        }
        if (secondary.Contains("export", StringComparison.OrdinalIgnoreCase))
        {
            return "Export";
        }

        return "Import";
    }
}
