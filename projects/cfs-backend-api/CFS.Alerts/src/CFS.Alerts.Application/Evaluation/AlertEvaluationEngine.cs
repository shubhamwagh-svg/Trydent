using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using CFS.Alerts.Application.Abstractions;
using CFS.Alerts.Application.Alerts;
using CFS.Alerts.Application.Alerts.Commands;
using CFS.Alerts.Application.Devices;
using CFS.Alerts.Application.DTOs;
using CFS.Alerts.Domain.Catalog;
using CFS.Alerts.Domain.Entities;
using CFS.Alerts.Domain.Enums;
using CFS.Alerts.Domain.Validation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace CFS.Alerts.Application.Evaluation;

public interface IAlertEvaluationEngine
{
    Task<EvaluationReportDto> EvaluateSiteAsync(Guid clientId, Guid siteId, CancellationToken ct = default);
}

/// <summary>
/// Cross-service verified alert evaluation engine.
/// Reads live snapshots from CFS.Gate, CFS.YardOps, and CFS.Admin and applies strict
/// positive and negative verification guards before raising or updating any alert.
/// </summary>
public sealed partial class AlertEvaluationEngine(
    IAlertsDbContext db,
    IGateDataReader gateReader,
    IYardOpsDataReader yardOpsReader,
    IAdminDataReader adminReader,
    IAlertRuleResolver ruleResolver,
    IAlertRealtimeDispatcher realtime,
    ISender sender,
    ILogger<AlertEvaluationEngine> logger,
    IConfiguration? configuration = null) : IAlertEvaluationEngine
{
    private static readonly Regex DestinationChangedRegex = MyDestinationChangedRegex();
    private static readonly ConcurrentDictionary<string, DateTimeOffset> ProcessedRealTimeEvents = new(StringComparer.Ordinal);

    [GeneratedRegex(@"Destination updated from '([^']+)' to '([^']+)'", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex MyDestinationChangedRegex();

    public async Task<EvaluationReportDto> EvaluateSiteAsync(Guid clientId, Guid siteId, CancellationToken ct = default)
    {
        var now = DateTimeOffset.UtcNow;
        if (!AlertGenerationToggle.IsEnabled(configuration))
        {
            return new EvaluationReportDto(
                clientId,
                siteId,
                now,
                0,
                0,
                0,
                [],
                ["Alert generation is disabled (Alerts:Enabled = false)."]);
        }

        var lookbackSince = now.AddHours(-24);
        var realTimeCutoff = AlertGenerationToggle.ResolveRealTimeCutoff(configuration, now);
        var rules = await ruleResolver.ResolveAllRulesAsync(clientId, siteId, ct);
        var settings = await ruleResolver.GetOrDefaultSettingsAsync(clientId, siteId, ct);

        var stats = new EvaluationStats { RealTimeCutoff = realTimeCutoff };
        var modulesEvaluated = new List<string>();
        var warnings = new List<string>();

        // 0. Probe cross-service interfaces first
        var gateProbe = await gateReader.CheckHealthAsync(ct);
        var yardProbe = await yardOpsReader.CheckHealthAsync(ct);
        var adminProbe = await adminReader.CheckHealthAsync(ct);

        await HandleInterfaceProbeAsync(clientId, siteId, gateProbe, stats, warnings, ct);
        await HandleInterfaceProbeAsync(clientId, siteId, yardProbe, stats, warnings, ct);
        await HandleInterfaceProbeAsync(clientId, siteId, adminProbe, stats, warnings, ct);

        GateEvaluationSnapshot? gate = null;
        YardOpsEvaluationSnapshot? yard = null;
        AdminEvaluationSnapshot? admin = null;

        if (gateProbe.IsHealthy)
        {
            try
            {
                gate = await gateReader.GetSiteSnapshotAsync(clientId, siteId, lookbackSince, ct);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Gate snapshot failed for site {SiteId}", siteId);
                warnings.Add($"CFS.Gate snapshot failed: {ex.Message}");
                await RaiseVerifiedAsync(new RaiseAlertCommand(
                    clientId, siteId, "SYSTEM_INTERFACE_DOWN",
                    ActualValue: $"CFS.Gate: {ex.Message}",
                    VerificationSummary: "Verified CFS.Gate snapshot query threw an exception.",
                    SourceService: "CFS.Alerts.Evaluator",
                    DeduplicationEntityOverride: "IFACE:CFS.GATE"), stats, ct);
            }
        }

        if (yardProbe.IsHealthy)
        {
            try
            {
                yard = await yardOpsReader.GetSiteSnapshotAsync(clientId, siteId, lookbackSince, ct);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "YardOps snapshot failed for site {SiteId}", siteId);
                warnings.Add($"CFS.YardOps snapshot failed: {ex.Message}");
                await RaiseVerifiedAsync(new RaiseAlertCommand(
                    clientId, siteId, "SYSTEM_INTERFACE_DOWN",
                    ActualValue: $"CFS.YardOps: {ex.Message}",
                    VerificationSummary: "Verified CFS.YardOps snapshot query threw an exception.",
                    SourceService: "CFS.Alerts.Evaluator",
                    DeduplicationEntityOverride: "IFACE:CFS.YARDOPS"), stats, ct);
            }
        }

        if (adminProbe.IsHealthy)
        {
            try
            {
                admin = await adminReader.GetSiteSnapshotAsync(clientId, siteId, lookbackSince, ct);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Admin snapshot failed for site {SiteId}", siteId);
                warnings.Add($"CFS.Admin snapshot failed: {ex.Message}");
                await RaiseVerifiedAsync(new RaiseAlertCommand(
                    clientId, siteId, "SYSTEM_INTERFACE_DOWN",
                    ActualValue: $"CFS.Admin: {ex.Message}",
                    VerificationSummary: "Verified CFS.Admin snapshot query threw an exception.",
                    SourceService: "CFS.Alerts.Evaluator",
                    DeduplicationEntityOverride: "IFACE:CFS.ADMIN"), stats, ct);
            }
        }

        // Build consolidated active-holds lookup across Gate (inventory_holds), YardOps (container_holds), and Alerts (system_security_holds)
        var activeHoldsByContainer = await BuildActiveHoldsIndexAsync(clientId, siteId, gate, yard, ct);
        var openCriticalAlertsByContainer = await db.Alerts.AsNoTracking()
            .Where(a => a.ClientId == clientId && a.SiteId == siteId && a.Status != AlertStatus.RESOLVED && a.Level == AlertLevel.CRITICAL && a.ContainerNo != null)
            .Select(a => a.ContainerNo!)
            .Distinct()
            .ToListAsync(ct);
        var openCriticalSet = openCriticalAlertsByContainer
            .Select(Iso6346CheckDigitValidator.Normalize)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        // 1 & 2. Gate In and Gate Out
        if (gate is not null)
        {
            await EvaluateGateInAsync(clientId, siteId, gate, activeHoldsByContainer, rules, stats, ct);
            modulesEvaluated.Add("GATE_IN");

            await EvaluateGateOutAsync(clientId, siteId, gate, yard, yardProbe.IsHealthy, activeHoldsByContainer, openCriticalSet, stats, ct);
            modulesEvaluated.Add("GATE_OUT");
        }
        else if (!gateProbe.IsHealthy)
        {
            // Gate-out live status unknown when Gate itself is unreachable
            await RaiseVerifiedAsync(new RaiseAlertCommand(
                clientId, siteId, "GATE_OUT_STATUS_UNKNOWN",
                ActualValue: "CFS.Gate unreachable",
                VerificationSummary: "Verified CFS.Gate health probe failed; live gate-out status cannot be confirmed.",
                SourceService: "CFS.Alerts.Evaluator",
                DeduplicationEntityOverride: "GATE_OUT_SYSTEM_DOWN"), stats, ct);
        }

        // 3, 4, 5. Tasks, Yard Map/Events, Stacker Operator
        if (yard is not null)
        {
            await EvaluateTasksAsync(clientId, siteId, yard, activeHoldsByContainer, rules, now, stats, ct);
            modulesEvaluated.Add("TASKS");

            await EvaluateYardAsync(clientId, siteId, yard, gate, activeHoldsByContainer, rules, settings, now, stats, ct);
            modulesEvaluated.Add("YARD");

            await EvaluateOperatorAsync(clientId, siteId, yard, activeHoldsByContainer, stats, ct);
            modulesEvaluated.Add("OPERATOR");
        }

        // 6. Customs Holds
        if (gate is not null || yard is not null)
        {
            await EvaluateHoldsAsync(clientId, siteId, gate, yard, settings, lookbackSince, stats, ct);
            modulesEvaluated.Add("HOLDS");
        }

        // 7. Inventory and Dwell Monitoring
        if (gate is not null)
        {
            await EvaluateInventoryAndDwellAsync(clientId, siteId, gate, yard, rules, now, stats, ct);
            modulesEvaluated.Add("INVENTORY");
        }

        // 8. Equipment and Sensor Master (heartbeats, offline timeout, network-down grouping, off-during-task, maintenance overdue, Gate camera telemetry, YardOps GPS/clock)
        await EvaluateDevicesAsync(clientId, siteId, gate, yard, rules, settings, now, stats, ct);
        modulesEvaluated.Add("DEVICES");

        // 9. Users, Roles, Security & Repeated Exception Patterns
        await EvaluateSecurityAndPatternsAsync(clientId, siteId, admin, rules, now, stats, ct);
        modulesEvaluated.Add("SECURITY");

        return new EvaluationReportDto(
            clientId,
            siteId,
            now,
            stats.Raised,
            stats.Updated,
            stats.AutoRecovered,
            modulesEvaluated,
            warnings);
    }

    private async Task HandleInterfaceProbeAsync(
        Guid clientId,
        Guid siteId,
        ServiceProbeResult probe,
        EvaluationStats stats,
        List<string> warnings,
        CancellationToken ct)
    {
        if (probe.IsHealthy)
        {
            return;
        }

        warnings.Add($"{probe.ServiceName} unavailable: {probe.ErrorMessage}");
        await RaiseVerifiedAsync(new RaiseAlertCommand(
            clientId,
            siteId,
            "SYSTEM_INTERFACE_DOWN",
            ActualValue: $"{probe.ServiceName}: {probe.ErrorMessage ?? "Unreachable"}",
            Description: $"Interface health check failed for {probe.ServiceName}: {probe.ErrorMessage}",
            VerificationSummary: $"Verified {probe.ServiceName} database/interface probe returned unhealthy.",
            SourceService: "CFS.Alerts.Evaluator",
            DeduplicationEntityOverride: $"IFACE:{probe.ServiceName.ToUpperInvariant()}"), stats, ct);
    }

    // =========================================================================
    // 1. GATE EVENTS: GATE IN
    // =========================================================================
    private async Task EvaluateGateInAsync(
        Guid clientId,
        Guid siteId,
        GateEvaluationSnapshot gate,
        Dictionary<string, List<ActiveHoldSummary>> activeHolds,
        IReadOnlyDictionary<string, EffectiveAlertRule> rules,
        EvaluationStats stats,
        CancellationToken ct)
    {
        var ocrThreshold = rules.TryGetValue("GATE_OCR_LOW_CONFIDENCE", out var ocrRule) && ocrRule.ThresholdValue.HasValue
            ? ocrRule.ThresholdValue.Value
            : 0.90;

        var visitsById = gate.Visits.ToDictionary(v => v.VisitId);
        var gatePassesByNo = gate.GatePasses
            .Where(gp => !string.IsNullOrWhiteSpace(gp.GatePassNumber))
            .GroupBy(gp => gp.GatePassNumber.Trim().ToUpperInvariant())
            .ToDictionary(g => g.Key, g => g.First());
        var customsByContainer = gate.Customs
            .GroupBy(c => Iso6346CheckDigitValidator.Normalize(c.ContainerNo))
            .ToDictionary(g => g.Key, g => g.First());

        foreach (var ev in gate.Events.Where(e => string.Equals(e.EventType, "GATE_IN", StringComparison.OrdinalIgnoreCase)))
        {
            visitsById.TryGetValue(ev.VisitId, out var visit);
            var isManual = string.Equals(ev.DeviceId, "MANUAL", StringComparison.OrdinalIgnoreCase) ||
                           string.Equals(visit?.Source, "MANUAL", StringComparison.OrdinalIgnoreCase);
            var detectedContainer = Iso6346CheckDigitValidator.Normalize(ev.DetectedContainerNumber);
            var detectedTruck = NormalizePlate(ev.DetectedTruckNumber);

            // 1a. GATE_MANUAL_ENTRY
            if (isManual)
            {
                await RaiseVerifiedAsync(new RaiseAlertCommand(
                    clientId, siteId, "GATE_MANUAL_ENTRY",
                    ContainerNo: detectedContainer,
                    VisitId: ev.VisitNumber,
                    DeviceId: ev.DeviceId,
                    UserId: ev.CreatedByUserId?.ToString(),
                    OccurredAt: ev.CapturedAt,
                    Images: ev.ImageUrls,
                    Description: $"Manual/emergency gate-in recorded for visit {ev.VisitNumber} (container {detectedContainer}).",
                    VerificationSummary: $"Verified visit source='{visit?.Source ?? "MANUAL"}', deviceId='{ev.DeviceId}'.",
                    SourceService: "CFS.Gate",
                    DeduplicationEntityOverride: $"V:{ev.VisitNumber}"), stats, ct);
            }

            // 1b. GATE_OCR_NOT_READ (only for non-manual camera reads!)
            if (!isManual && (IsUnreadable(ev.DetectedContainerNumber) || IsUnreadable(ev.DetectedTruckNumber)))
            {
                await RaiseVerifiedAsync(new RaiseAlertCommand(
                    clientId, siteId, "GATE_OCR_NOT_READ",
                    ContainerNo: IsUnreadable(ev.DetectedContainerNumber) ? null : detectedContainer,
                    VisitId: ev.VisitNumber,
                    DeviceId: ev.DeviceId,
                    ActualValue: $"Container='{ev.DetectedContainerNumber}', Truck='{ev.DetectedTruckNumber}'",
                    OccurredAt: ev.CapturedAt,
                    Images: ev.ImageUrls,
                    VerificationSummary: "Verified non-manual camera gate-in event returned empty or UNKNOWN container/truck number.",
                    SourceService: "CFS.Gate",
                    DeduplicationEntityOverride: $"V:{ev.VisitNumber}"), stats, ct);
            }

            // 1c. GATE_OCR_LOW_CONFIDENCE (only for non-manual reads where confidence is explicitly recorded & below threshold)
            if (!isManual)
            {
                var lowContainerConf = ev.DetectedContainerConfidence.HasValue && ev.DetectedContainerConfidence.Value < ocrThreshold;
                var lowTruckConf = ev.DetectedTruckConfidence.HasValue && ev.DetectedTruckConfidence.Value < ocrThreshold;
                if (lowContainerConf || lowTruckConf)
                {
                    var minConf = Math.Min(ev.DetectedContainerConfidence ?? 1.0, ev.DetectedTruckConfidence ?? 1.0);
                    await RaiseVerifiedAsync(new RaiseAlertCommand(
                        clientId, siteId, "GATE_OCR_LOW_CONFIDENCE",
                        ContainerNo: detectedContainer,
                        VisitId: ev.VisitNumber,
                        DeviceId: ev.DeviceId,
                        ExpectedValue: $">= {ocrThreshold:P0}",
                        ActualValue: $"{minConf:P1}",
                        OccurredAt: ev.CapturedAt,
                        Images: ev.ImageUrls,
                        VerificationSummary: $"Verified non-manual OCR confidence {minConf:F3} < configured limit {ocrThreshold:F2}.",
                        SourceService: "CFS.Gate"), stats, ct);
                }
            }

            // 1d. GATE_IN_CONTAINER_MISMATCH — compare camera read against authorised gate pass or authorised visit container
            if (visit is not null && !IsUnreadable(ev.DetectedContainerNumber))
            {
                string? authorizedContainer = null;
                if (!string.IsNullOrWhiteSpace(visit.GatePassNo) &&
                    gatePassesByNo.TryGetValue(visit.GatePassNo.Trim().ToUpperInvariant(), out var gp))
                {
                    authorizedContainer = Iso6346CheckDigitValidator.Normalize(gp.ContainerNumber);
                }
                else if (!string.IsNullOrWhiteSpace(visit.ContainerNumber) &&
                         !string.Equals(Iso6346CheckDigitValidator.Normalize(visit.ContainerNumber), detectedContainer, StringComparison.OrdinalIgnoreCase))
                {
                    authorizedContainer = Iso6346CheckDigitValidator.Normalize(visit.ContainerNumber);
                }

                if (!string.IsNullOrWhiteSpace(authorizedContainer) &&
                    !string.Equals(authorizedContainer, detectedContainer, StringComparison.OrdinalIgnoreCase))
                {
                    await RaiseVerifiedAsync(new RaiseAlertCommand(
                        clientId, siteId, "GATE_IN_CONTAINER_MISMATCH",
                        ContainerNo: detectedContainer,
                        VisitId: ev.VisitNumber,
                        DeviceId: ev.DeviceId,
                        ExpectedValue: authorizedContainer,
                        ActualValue: detectedContainer,
                        OccurredAt: ev.CapturedAt,
                        Images: ev.ImageUrls,
                        VerificationSummary: $"Verified detected gate-in container '{detectedContainer}' != authorised '{authorizedContainer}'.",
                        SourceService: "CFS.Gate"), stats, ct);
                }
            }

            // 1e. GATE_IN_TRUCK_MISMATCH — compare detected truck against authorised visit/trailer truck number
            if (visit is not null && !IsUnreadable(ev.DetectedTruckNumber))
            {
                var expectedTruck = !string.IsNullOrWhiteSpace(visit.TrailerNumber)
                    ? NormalizePlate(visit.TrailerNumber)
                    : NormalizePlate(visit.TruckNumber);

                if (!string.IsNullOrWhiteSpace(expectedTruck) &&
                    !string.Equals(expectedTruck, detectedTruck, StringComparison.OrdinalIgnoreCase))
                {
                    await RaiseVerifiedAsync(new RaiseAlertCommand(
                        clientId, siteId, "GATE_IN_TRUCK_MISMATCH",
                        ContainerNo: detectedContainer,
                        VisitId: ev.VisitNumber,
                        DeviceId: ev.DeviceId,
                        ExpectedValue: expectedTruck,
                        ActualValue: detectedTruck,
                        OccurredAt: ev.CapturedAt,
                        Images: ev.ImageUrls,
                        VerificationSummary: $"Verified detected truck '{detectedTruck}' != authorised truck '{expectedTruck}'.",
                        SourceService: "CFS.Gate"), stats, ct);
                }
            }

            // 1f. GATE_IN_HOLD_OR_SCAN — active hold, on_hold flag, or customs scan list/awaited
            if (!string.IsNullOrWhiteSpace(detectedContainer))
            {
                var hasActiveHold = activeHolds.TryGetValue(detectedContainer, out var holds) && holds.Count > 0;
                var visitOnHold = visit?.OnHold == true;
                var scanFlagged = customsByContainer.TryGetValue(detectedContainer, out var customs) &&
                                  (customs.CustomsStatus.Contains("SCAN", StringComparison.OrdinalIgnoreCase) ||
                                   customs.CustomsStatus.Contains("HOLD", StringComparison.OrdinalIgnoreCase) ||
                                   customs.CustomsStatus.Contains("AWAIT", StringComparison.OrdinalIgnoreCase));

                if (hasActiveHold || visitOnHold || scanFlagged)
                {
                    var holdRef = holds?.FirstOrDefault()?.Ref;
                    var reasonDetail = hasActiveHold
                        ? $"Active hold ({holds![0].Type}: {holds[0].Ref})"
                        : scanFlagged
                            ? $"Customs scan status: {customs!.CustomsStatus}"
                            : "Container flagged on_hold at gate-in";

                    await RaiseVerifiedAsync(new RaiseAlertCommand(
                        clientId, siteId, "GATE_IN_HOLD_OR_SCAN",
                        ContainerNo: detectedContainer,
                        VisitId: ev.VisitNumber,
                        HoldId: holdRef,
                        DeviceId: ev.DeviceId,
                        ActualValue: reasonDetail,
                        OccurredAt: ev.CapturedAt,
                        Images: ev.ImageUrls,
                        VerificationSummary: $"Verified gate-in hold/scan condition: {reasonDetail}.",
                        SourceService: "CFS.Gate"), stats, ct);
                }
            }

            // 1g. GATE_CONTAINER_DAMAGED — damage flagged on visit container at gate-in
            if (visit?.DamageFlag == true)
            {
                await RaiseVerifiedAsync(new RaiseAlertCommand(
                    clientId, siteId, "GATE_CONTAINER_DAMAGED",
                    ContainerNo: detectedContainer,
                    VisitId: ev.VisitNumber,
                    DeviceId: ev.DeviceId,
                    OccurredAt: ev.CapturedAt,
                    Images: ev.ImageUrls,
                    VerificationSummary: $"Verified visit_containers.damage_flag=true on visit {ev.VisitNumber}.",
                    SourceService: "CFS.Gate"), stats, ct);
            }
        }
    }

    // =========================================================================
    // 2. GATE EVENTS: GATE OUT
    // =========================================================================
    private async Task EvaluateGateOutAsync(
        Guid clientId,
        Guid siteId,
        GateEvaluationSnapshot gate,
        YardOpsEvaluationSnapshot? yard,
        bool yardHealthy,
        Dictionary<string, List<ActiveHoldSummary>> activeHolds,
        HashSet<string> openCriticalContainers,
        EvaluationStats stats,
        CancellationToken ct)
    {
        var visitsById = gate.Visits.ToDictionary(v => v.VisitId);
        var gateInByVisit = gate.Events
            .Where(e => string.Equals(e.EventType, "GATE_IN", StringComparison.OrdinalIgnoreCase))
            .GroupBy(e => e.VisitId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.CapturedAt).First());
        var invByContainer = gate.InventoryContainers
            .GroupBy(c => Iso6346CheckDigitValidator.Normalize(c.ContainerNo))
            .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.CreatedAt).First());
        var docsByContainer = gate.Documents
            .GroupBy(d => Iso6346CheckDigitValidator.Normalize(d.ContainerNo))
            .ToDictionary(g => g.Key, g => g.ToList());
        var gatePassesByContainer = gate.GatePasses
            .GroupBy(gp => Iso6346CheckDigitValidator.Normalize(gp.ContainerNumber))
            .ToDictionary(g => g.Key, g => g.ToList());
        var completedTasksByContainer = yard?.Tasks
            .Where(t => string.Equals(t.Status, "COMPLETED", StringComparison.OrdinalIgnoreCase))
            .GroupBy(t => Iso6346CheckDigitValidator.Normalize(t.ContainerNo))
            .ToDictionary(g => g.Key, g => g.ToList())
            ?? new Dictionary<string, List<YardTaskSnapshot>>();

        foreach (var ev in gate.Events.Where(e => string.Equals(e.EventType, "GATE_OUT", StringComparison.OrdinalIgnoreCase)))
        {
            visitsById.TryGetValue(ev.VisitId, out var visit);
            var outContainer = Iso6346CheckDigitValidator.Normalize(ev.DetectedContainerNumber);
            var outTruck = NormalizePlate(ev.DetectedTruckNumber);

            // 2a. GATE_OUT_STATUS_UNKNOWN if YardOps is unreachable during gate-out verification
            if (!yardHealthy)
            {
                await RaiseVerifiedAsync(new RaiseAlertCommand(
                    clientId, siteId, "GATE_OUT_STATUS_UNKNOWN",
                    ContainerNo: outContainer,
                    VisitId: ev.VisitNumber,
                    DeviceId: ev.DeviceId,
                    ActualValue: "CFS.YardOps unreachable during gate-out verification",
                    OccurredAt: ev.CapturedAt,
                    VerificationSummary: "Verified CFS.YardOps is down; cannot confirm live task/yard clearance for gate-out.",
                    SourceService: "CFS.Gate"), stats, ct);
            }

            // 2b. GATE_OUT_MISMATCH — container or truck differs from gate-in record
            if (gateInByVisit.TryGetValue(ev.VisitId, out var gateIn))
            {
                var inContainer = Iso6346CheckDigitValidator.Normalize(gateIn.DetectedContainerNumber);
                var inTruck = NormalizePlate(gateIn.DetectedTruckNumber);
                var containerDiff = !string.IsNullOrEmpty(inContainer) && !string.IsNullOrEmpty(outContainer) &&
                                    !string.Equals(inContainer, outContainer, StringComparison.OrdinalIgnoreCase);
                var truckDiff = !string.IsNullOrEmpty(inTruck) && !string.IsNullOrEmpty(outTruck) &&
                                !string.Equals(inTruck, outTruck, StringComparison.OrdinalIgnoreCase);

                if (containerDiff || truckDiff)
                {
                    await RaiseVerifiedAsync(new RaiseAlertCommand(
                        clientId, siteId, "GATE_OUT_MISMATCH",
                        ContainerNo: outContainer,
                        VisitId: ev.VisitNumber,
                        DeviceId: ev.DeviceId,
                        ExpectedValue: $"Container={inContainer}, Truck={inTruck}",
                        ActualValue: $"Container={outContainer}, Truck={outTruck}",
                        OccurredAt: ev.CapturedAt,
                        Images: ev.ImageUrls,
                        VerificationSummary: $"Verified GATE_OUT vs GATE_IN mismatch on visit {ev.VisitNumber}.",
                        SourceService: "CFS.Gate"), stats, ct);
                }
            }

            // 2c. GATE_OUT_SEAL_MISMATCH — seal on visit differs from inventory record
            if (visit is not null && !string.IsNullOrWhiteSpace(visit.SealNo) &&
                invByContainer.TryGetValue(outContainer, out var inv) &&
                !string.IsNullOrWhiteSpace(inv.SealNo) &&
                !string.Equals(visit.SealNo.Trim(), inv.SealNo.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                await RaiseVerifiedAsync(new RaiseAlertCommand(
                    clientId, siteId, "GATE_OUT_SEAL_MISMATCH",
                    ContainerNo: outContainer,
                    VisitId: ev.VisitNumber,
                    DeviceId: ev.DeviceId,
                    ExpectedValue: inv.SealNo.Trim(),
                    ActualValue: visit.SealNo.Trim(),
                    OccurredAt: ev.CapturedAt,
                    Images: ev.ImageUrls,
                    VerificationSummary: $"Verified gate-out seal '{visit.SealNo.Trim()}' != system inventory seal '{inv.SealNo.Trim()}'.",
                    SourceService: "CFS.Gate"), stats, ct);
            }

            // 2d. GATE_OUT_ACTIVE_HOLD — any active regulatory or security hold
            if (activeHolds.TryGetValue(outContainer, out var holds) && holds.Count > 0)
            {
                await RaiseVerifiedAsync(new RaiseAlertCommand(
                    clientId, siteId, "GATE_OUT_ACTIVE_HOLD",
                    ContainerNo: outContainer,
                    VisitId: ev.VisitNumber,
                    HoldId: holds[0].Ref,
                    DeviceId: ev.DeviceId,
                    ActualValue: $"{holds[0].Type} ({holds[0].Ref})",
                    OccurredAt: ev.CapturedAt,
                    Images: ev.ImageUrls,
                    VerificationSummary: $"Verified active hold '{holds[0].Type}' ({holds[0].Ref}) present at gate-out.",
                    SourceService: "CFS.Gate"), stats, ct);
            }

            // 2e. GATE_OUT_TASK_MISSING — no completed task in YardOps
            if (yard is not null && !completedTasksByContainer.ContainsKey(outContainer))
            {
                await RaiseVerifiedAsync(new RaiseAlertCommand(
                    clientId, siteId, "GATE_OUT_TASK_MISSING",
                    ContainerNo: outContainer,
                    VisitId: ev.VisitNumber,
                    DeviceId: ev.DeviceId,
                    OccurredAt: ev.CapturedAt,
                    VerificationSummary: $"Verified no COMPLETED yard task found in CFS.YardOps for container {outContainer} at gate-out.",
                    SourceService: "CFS.Gate"), stats, ct);
            }

            // 2f. GATE_OUT_DOCUMENT_MISSING — missing gate pass AND missing approved documents
            var hasGatePass = !string.IsNullOrWhiteSpace(visit?.GatePassNo) ||
                              (gatePassesByContainer.TryGetValue(outContainer, out var gps) &&
                               gps.Any(g => !string.Equals(g.Status, "CANCELLED", StringComparison.OrdinalIgnoreCase)));
            var docsApproved = string.Equals(visit?.DocsStatus, "Approved", StringComparison.OrdinalIgnoreCase) ||
                               (docsByContainer.TryGetValue(outContainer, out var docs) && docs.Count > 0);

            if (!hasGatePass || !docsApproved)
            {
                await RaiseVerifiedAsync(new RaiseAlertCommand(
                    clientId, siteId, "GATE_OUT_DOCUMENT_MISSING",
                    ContainerNo: outContainer,
                    VisitId: ev.VisitNumber,
                    DeviceId: ev.DeviceId,
                    ActualValue: $"HasGatePass={hasGatePass}, DocsApproved={docsApproved}",
                    OccurredAt: ev.CapturedAt,
                    VerificationSummary: $"Verified missing gate-out clearance document (HasGatePass={hasGatePass}, DocsApproved={docsApproved}).",
                    SourceService: "CFS.Gate"), stats, ct);
            }

            // 2g. GATE_OUT_OPEN_ALERT — unresolved Critical alert on this container
            if (openCriticalContainers.Contains(outContainer))
            {
                await RaiseVerifiedAsync(new RaiseAlertCommand(
                    clientId, siteId, "GATE_OUT_OPEN_ALERT",
                    ContainerNo: outContainer,
                    VisitId: ev.VisitNumber,
                    DeviceId: ev.DeviceId,
                    OccurredAt: ev.CapturedAt,
                    VerificationSummary: $"Verified container {outContainer} has an unresolved CRITICAL alert in CFS.Alerts.",
                    SourceService: "CFS.Gate"), stats, ct);
            }
        }
    }

    // =========================================================================
    // 3. TASKS
    // =========================================================================
    private async Task EvaluateTasksAsync(
        Guid clientId,
        Guid siteId,
        YardOpsEvaluationSnapshot yard,
        Dictionary<string, List<ActiveHoldSummary>> activeHolds,
        IReadOnlyDictionary<string, EffectiveAlertRule> rules,
        DateTimeOffset now,
        EvaluationStats stats,
        CancellationToken ct)
    {
        var destPendingMinutes = rules.TryGetValue("TASK_DESTINATION_PENDING", out var dpRule) && dpRule.ThresholdValue.HasValue
            ? dpRule.ThresholdValue.Value
            : 15.0;
        var dueSoonMinutes = rules.TryGetValue("TASK_DUE_SOON", out var dsRule) && dsRule.ThresholdValue.HasValue
            ? dsRule.ThresholdValue.Value
            : 30.0;

        var tasksById = yard.Tasks.ToDictionary(t => t.Id, StringComparer.OrdinalIgnoreCase);

        // 3a. TASK_WRONG_DESTINATION — verified via TaskYardEventSyncService audit logs OR direct drop mismatch
        foreach (var audit in yard.TaskAudits.Where(a =>
                     !string.IsNullOrWhiteSpace(a.TaskId) &&
                     (string.Equals(a.Action, "HARDWARE_DROP_COMPLETED", StringComparison.OrdinalIgnoreCase) ||
                      string.Equals(a.Action, "HARDWARE_DROP_SYNCED_ON_START", StringComparison.OrdinalIgnoreCase) ||
                      string.Equals(a.Action, "YARD_EVENT_LOCATION_SYNCED", StringComparison.OrdinalIgnoreCase))))
        {
            var match = DestinationChangedRegex.Match(audit.Details);
            if (!match.Success)
            {
                continue;
            }

            var plannedSlot = match.Groups[1].Value.Trim();
            var actualSlot = match.Groups[2].Value.Trim();
            if (string.IsNullOrWhiteSpace(plannedSlot) ||
                IsPendingDestination(plannedSlot) ||
                string.Equals(plannedSlot, actualSlot, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            tasksById.TryGetValue(audit.TaskId!, out var task);
            var matchingDrop = yard.YardEvents.FirstOrDefault(e =>
                e.EventStatus == 2 && string.Equals(e.TaskId, audit.TaskId, StringComparison.OrdinalIgnoreCase));

            await RaiseVerifiedAsync(new RaiseAlertCommand(
                clientId, siteId, "TASK_WRONG_DESTINATION",
                ContainerNo: task?.ContainerNo ?? matchingDrop?.ContainerNumber,
                TaskId: audit.TaskId,
                YardEventId: matchingDrop?.Id.ToString(),
                ExpectedValue: plannedSlot,
                ActualValue: actualSlot,
                Location: actualSlot,
                OperatorId: task?.OperatorId,
                EquipmentId: task?.EquipmentId ?? matchingDrop?.DeviceId,
                OccurredAt: audit.PerformedAt,
                Images: matchingDrop?.ImageUrls,
                VerificationSummary: $"Verified drop slot '{actualSlot}' != planned task destination '{plannedSlot}' from task audit log {audit.Id}.",
                SourceService: "CFS.YardOps"), stats, ct);
        }

        // Also check linked drop events directly in case audit wasn't written yet
        foreach (var ev in yard.YardEvents.Where(e => e.EventStatus == 2 && !string.IsNullOrWhiteSpace(e.TaskId)))
        {
            if (!tasksById.TryGetValue(ev.TaskId!, out var task))
            {
                continue;
            }

            // 3b. TASK_EXPIRED_USED — container moved on an expired or cancelled task
            var isExpired = (task.Due.HasValue && ev.EventTimestamp > task.Due.Value) ||
                            string.Equals(task.Status, "CANCELLED", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(task.Status, "FAILED", StringComparison.OrdinalIgnoreCase);

            if (isExpired)
            {
                await RaiseVerifiedAsync(new RaiseAlertCommand(
                    clientId, siteId, "TASK_EXPIRED_USED",
                    ContainerNo: ev.ContainerNumber,
                    TaskId: task.Id,
                    YardEventId: ev.Id.ToString(),
                    ExpectedValue: task.Due?.ToString("O") ?? task.Status,
                    ActualValue: ev.EventTimestamp.ToString("O"),
                    Location: ev.ParkingSpotName,
                    OperatorId: task.OperatorId,
                    EquipmentId: ev.DeviceId,
                    OccurredAt: ev.EventTimestamp,
                    Images: ev.ImageUrls,
                    VerificationSummary: $"Verified yard event {ev.Id} executed at {ev.EventTimestamp:O} after task {task.Id} expired/status={task.Status}.",
                    SourceService: "CFS.YardOps"), stats, ct);
            }
        }

        foreach (var task in yard.Tasks)
        {
            var normContainer = Iso6346CheckDigitValidator.Normalize(task.ContainerNo);
            var isTerminal = task.Status is "COMPLETED" or "CANCELLED" or "FAILED";

            // 3c. TASK_HELD_CONTAINER — delivery/pickup/loading task for held container (exclude hold-zone transfer)
            if (!isTerminal &&
                activeHolds.TryGetValue(normContainer, out var holds) && holds.Count > 0 &&
                !task.Destination.Contains("HOLD", StringComparison.OrdinalIgnoreCase) &&
                (string.Equals(task.Type, "PICKUP", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(task.Type, "DELIVERY", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(task.Type, "LOADING", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(task.Destination, "GATE", StringComparison.OrdinalIgnoreCase) ||
                 task.Destination.Contains("GATE", StringComparison.OrdinalIgnoreCase)))
            {
                await RaiseVerifiedAsync(new RaiseAlertCommand(
                    clientId, siteId, "TASK_HELD_CONTAINER",
                    ContainerNo: normContainer,
                    TaskId: task.Id,
                    HoldId: holds[0].Ref,
                    OperatorId: task.OperatorId,
                    EquipmentId: task.EquipmentId,
                    ActualValue: $"{task.Type} -> {task.Destination} (Hold: {holds[0].Type})",
                    OccurredAt: task.CreatedAt,
                    VerificationSummary: $"Verified active {task.Type} task {task.Id} created for held container {normContainer}.",
                    SourceService: "CFS.YardOps"), stats, ct);
            }

            // 3d. TASK_DESTINATION_PENDING
            if (!isTerminal &&
                IsPendingDestination(task.Destination) &&
                (now - task.CreatedAt).TotalMinutes >= destPendingMinutes)
            {
                await RaiseVerifiedAsync(new RaiseAlertCommand(
                    clientId, siteId, "TASK_DESTINATION_PENDING",
                    ContainerNo: normContainer,
                    TaskId: task.Id,
                    ExpectedValue: $"Destination assigned within {destPendingMinutes:F0}m",
                    ActualValue: $"Pending for {(now - task.CreatedAt).TotalMinutes:F0}m",
                    OccurredAt: task.CreatedAt,
                    VerificationSummary: $"Verified task {task.Id} still has no destination after {(now - task.CreatedAt).TotalMinutes:F0} minutes.",
                    SourceService: "CFS.YardOps",
                    EffectiveTriggerAt: task.CreatedAt.AddMinutes(destPendingMinutes)), stats, ct);
            }

            // 3e. TASK_OVERDUE & 3f. TASK_DUE_SOON
            if (!isTerminal && task.Due.HasValue)
            {
                if (now > task.Due.Value || string.Equals(task.Sla, "OVERDUE", StringComparison.OrdinalIgnoreCase))
                {
                    await RaiseVerifiedAsync(new RaiseAlertCommand(
                        clientId, siteId, "TASK_OVERDUE",
                        ContainerNo: normContainer,
                        TaskId: task.Id,
                        OperatorId: task.OperatorId,
                        EquipmentId: task.EquipmentId,
                        ExpectedValue: task.Due.Value.ToString("O"),
                        ActualValue: $"Overdue by {(now - task.Due.Value).TotalMinutes:F0}m",
                        OccurredAt: task.Due.Value,
                        VerificationSummary: $"Verified non-terminal task {task.Id} passed due time {task.Due.Value:O}.",
                        SourceService: "CFS.YardOps"), stats, ct);
                }
                else
                {
                    var minutesLeft = (task.Due.Value - now).TotalMinutes;
                    if (minutesLeft <= dueSoonMinutes && minutesLeft > 0)
                    {
                        await RaiseVerifiedAsync(new RaiseAlertCommand(
                            clientId, siteId, "TASK_DUE_SOON",
                            ContainerNo: normContainer,
                            TaskId: task.Id,
                            OperatorId: task.OperatorId,
                            EquipmentId: task.EquipmentId,
                            ExpectedValue: task.Due.Value.ToString("O"),
                            ActualValue: $"{minutesLeft:F0}m remaining",
                            OccurredAt: now,
                            VerificationSummary: $"Verified open task {task.Id} has {minutesLeft:F0}m remaining (<= {dueSoonMinutes:F0}m threshold).",
                            SourceService: "CFS.YardOps",
                            EffectiveTriggerAt: task.Due.Value.AddMinutes(-dueSoonMinutes)), stats, ct);
                    }
                }
            }

            // 3g. TASK_DESTINATION_OVERRIDDEN
            if (!string.IsNullOrWhiteSpace(task.OverrideReason))
            {
                await RaiseVerifiedAsync(new RaiseAlertCommand(
                    clientId, siteId, "TASK_DESTINATION_OVERRIDDEN",
                    ContainerNo: normContainer,
                    TaskId: task.Id,
                    UserId: task.CreatedBy,
                    ActualValue: $"{task.Destination} (Reason: {task.OverrideReason})",
                    OccurredAt: task.UpdatedAt,
                    VerificationSummary: $"Verified planner override reason recorded on task {task.Id}.",
                    SourceService: "CFS.YardOps",
                    DeduplicationEntityOverride: $"T:{task.Id}"), stats, ct);
            }
        }
    }

    // =========================================================================
    // 4. YARD MAP AND YARD EVENTS
    // =========================================================================
    private async Task EvaluateYardAsync(
        Guid clientId,
        Guid siteId,
        YardOpsEvaluationSnapshot yard,
        GateEvaluationSnapshot? gate,
        Dictionary<string, List<ActiveHoldSummary>> activeHolds,
        IReadOnlyDictionary<string, EffectiveAlertRule> rules,
        SiteAlertSettings settings,
        DateTimeOffset now,
        EvaluationStats stats,
        CancellationToken ct)
    {
        var ocrThreshold = rules.TryGetValue("YARD_CONTAINER_UNVERIFIED", out var yOcrRule) && yOcrRule.ThresholdValue.HasValue
            ? yOcrRule.ThresholdValue.Value
            : 0.90;
        var pickNotDroppedMinutes = rules.TryGetValue("YARD_PICK_NOT_DROPPED", out var pndRule) && pndRule.ThresholdValue.HasValue
            ? pndRule.ThresholdValue.Value
            : 30.0;
        var longstandingDays = rules.TryGetValue("YARD_AFTER_HOURS_MOVE", out var ahRule) && ahRule.ThresholdValue.HasValue
            ? ahRule.ThresholdValue.Value
            : 20.0;

        var restrictedZones = AlertMapper.DeserializeStringList(settings.RestrictedZonesJson)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        // Also pull restricted blocks from CFS.YardOps zones & zone_categories
        var restrictedBlocks = yard.Zones
            .Where(z =>
                restrictedZones.Contains(z.ZoneId) ||
                restrictedZones.Contains(z.ZoneName) ||
                restrictedZones.Contains(z.CategoryCode) ||
                z.CategoryName.Contains("RESTRICT", StringComparison.OrdinalIgnoreCase) ||
                z.CategoryName.Contains("SECLUD", StringComparison.OrdinalIgnoreCase) ||
                z.CategoryName.Contains("DARK", StringComparison.OrdinalIgnoreCase))
            .SelectMany(z => z.Blocks)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var invByContainer = gate?.InventoryContainers
            .GroupBy(c => Iso6346CheckDigitValidator.Normalize(c.ContainerNo))
            .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.CreatedAt).First())
            ?? new Dictionary<string, GateInventoryContainerSnapshot>();

        var placementByContainer = yard.ActivePlacements
            .GroupBy(p => Iso6346CheckDigitValidator.Normalize(p.ContainerNumber))
            .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.PlacedAt).First());

        var placementBySlot = yard.ActivePlacements
            .GroupBy(p => p.ParkingLocation.Trim().ToUpperInvariant())
            .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.PlacedAt).First());

        var approvedMoves = yard.Approvals
            .Where(a => string.Equals(a.Status, "APPROVED", StringComparison.OrdinalIgnoreCase))
            .ToList();

        var eventsByContainer = yard.YardEvents
            .GroupBy(e => Iso6346CheckDigitValidator.Normalize(e.ContainerNumber))
            .ToDictionary(g => g.Key, g => g.OrderBy(x => x.EventTimestamp).ToList());

        foreach (var ev in yard.YardEvents)
        {
            var normContainer = Iso6346CheckDigitValidator.Normalize(ev.ContainerNumber);
            var gpsStr = ev.Latitude.HasValue && ev.Longitude.HasValue
                ? $"{ev.Latitude.Value:F6},{ev.Longitude.Value:F6}"
                : null;

            // 4a. YARD_UNKNOWN_LOCATION — Drop GPS matches no parking spot (exclude GateOut)
            if (ev.EventStatus == 2 && !ev.IsGateOut &&
                !ev.ParkingSpotId.HasValue &&
                (string.IsNullOrWhiteSpace(ev.ParkingSpotName) || string.Equals(ev.ParkingSpotName, "UNKNOWN", StringComparison.OrdinalIgnoreCase)))
            {
                await RaiseVerifiedAsync(new RaiseAlertCommand(
                    clientId, siteId, "YARD_UNKNOWN_LOCATION",
                    ContainerNo: normContainer,
                    YardEventId: ev.Id.ToString(),
                    EquipmentId: ev.DeviceId,
                    DeviceId: ev.DeviceId,
                    Gps: gpsStr,
                    ActualValue: gpsStr ?? "No GPS/slot match",
                    OccurredAt: ev.EventTimestamp,
                    Images: ev.ImageUrls,
                    VerificationSummary: $"Verified DROP yard_event {ev.Id} matched no parking spot polygon.",
                    SourceService: "CFS.YardOps"), stats, ct);
            }

            // 4b. YARD_CONTAINER_UNVERIFIED — low OCR, invalid ISO 6346 check digit, or slot container mismatch
            if (!string.IsNullOrWhiteSpace(normContainer) && !string.Equals(normContainer, "UNKNOWN", StringComparison.OrdinalIgnoreCase))
            {
                var reasons = new List<string>();
                if (ev.ContainerConfidence > 0 && ev.ContainerConfidence < ocrThreshold)
                {
                    reasons.Add($"OCR confidence {ev.ContainerConfidence:P1} < {ocrThreshold:P0}");
                }
                if (!Iso6346CheckDigitValidator.IsValid(normContainer))
                {
                    reasons.Add("ISO 6346 check digit failed");
                }
                if (ev.EventStatus == 1 && !string.IsNullOrWhiteSpace(ev.ParkingSpotName) &&
                    placementBySlot.TryGetValue(ev.ParkingSpotName.Trim().ToUpperInvariant(), out var slotPlacement) &&
                    !string.Equals(Iso6346CheckDigitValidator.Normalize(slotPlacement.ContainerNumber), normContainer, StringComparison.OrdinalIgnoreCase))
                {
                    reasons.Add($"Read '{normContainer}' != recorded slot container '{slotPlacement.ContainerNumber}'");
                }

                if (reasons.Count > 0)
                {
                    await RaiseVerifiedAsync(new RaiseAlertCommand(
                        clientId, siteId, "YARD_CONTAINER_UNVERIFIED",
                        ContainerNo: normContainer,
                        YardEventId: ev.Id.ToString(),
                        Location: ev.ParkingSpotName,
                        Gps: gpsStr,
                        EquipmentId: ev.DeviceId,
                        DeviceId: ev.DeviceId,
                        ActualValue: string.Join("; ", reasons),
                        OccurredAt: ev.EventTimestamp,
                        Images: ev.ImageUrls,
                        VerificationSummary: $"Verified container unverified condition: {string.Join("; ", reasons)}.",
                        SourceService: "CFS.YardOps"), stats, ct);
                }
            }

            // 4c. YARD_MOVE_WITHOUT_TASK & 4d. YARD_SHUFFLE_OUTSIDE_BLOCK
            if (string.IsNullOrWhiteSpace(ev.TaskId) && !ev.IsGateOut)
            {
                var hasMatchingTask = yard.Tasks.Any(t =>
                    string.Equals(Iso6346CheckDigitValidator.Normalize(t.ContainerNo), normContainer, StringComparison.OrdinalIgnoreCase) &&
                    t.Status is not ("CANCELLED" or "FAILED") &&
                    t.CreatedAt <= ev.EventTimestamp.AddMinutes(15) &&
                    (!t.CompletedAt.HasValue || t.CompletedAt.Value >= ev.EventTimestamp.AddMinutes(-15)));

                var hasApprovedManualMove = approvedMoves.Any(a =>
                    string.Equals(Iso6346CheckDigitValidator.Normalize(a.ContainerNo), normContainer, StringComparison.OrdinalIgnoreCase) &&
                    a.CreatedAt <= ev.EventTimestamp.AddMinutes(30));

                // Check if this is a valid same-block shuffle (supporting an active task in the same block)
                var eventBlock = ExtractBlock(ev.ParkingSpotName);
                var prevPick = eventsByContainer.TryGetValue(normContainer, out var cEvents)
                    ? cEvents.LastOrDefault(x => x.EventStatus == 1 && x.EventTimestamp <= ev.EventTimestamp && (ev.EventTimestamp - x.EventTimestamp).TotalMinutes <= 60)
                    : null;
                var prevPickBlock = ExtractBlock(prevPick?.ParkingSpotName);

                var activeTaskInSameBlock = !string.IsNullOrEmpty(eventBlock) && yard.Tasks.Any(t =>
                    t.Status is "IN_PROGRESS" or "ASSIGNED" or "PICKUP_DONE" or "ARRIVED_AT_PICKUP" &&
                    (string.Equals(ExtractBlock(t.Source), eventBlock, StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(ExtractBlock(t.Destination), eventBlock, StringComparison.OrdinalIgnoreCase)));

                if (!hasMatchingTask && !hasApprovedManualMove)
                {
                    var isShuffleOutsideBlock = ev.EventStatus == 2 &&
                                                !string.IsNullOrEmpty(prevPickBlock) &&
                                                !string.IsNullOrEmpty(eventBlock) &&
                                                !string.Equals(prevPickBlock, eventBlock, StringComparison.OrdinalIgnoreCase) &&
                                                yard.Tasks.Any(t =>
                                                    t.Status is "IN_PROGRESS" or "ASSIGNED" or "PICKUP_DONE" &&
                                                    string.Equals(ExtractBlock(t.Source), prevPickBlock, StringComparison.OrdinalIgnoreCase));

                    if (isShuffleOutsideBlock)
                    {
                        await RaiseVerifiedAsync(new RaiseAlertCommand(
                            clientId, siteId, "YARD_SHUFFLE_OUTSIDE_BLOCK",
                            ContainerNo: normContainer,
                            YardEventId: ev.Id.ToString(),
                            ExpectedValue: $"Block {prevPickBlock}",
                            ActualValue: $"Block {eventBlock} ({ev.ParkingSpotName})",
                            Location: ev.ParkingSpotName,
                            Gps: gpsStr,
                            EquipmentId: ev.DeviceId,
                            OccurredAt: ev.EventTimestamp,
                            Images: ev.ImageUrls,
                            VerificationSummary: $"Verified shuffled container dropped in block '{eventBlock}' outside source block '{prevPickBlock}' without its own task.",
                            SourceService: "CFS.YardOps"), stats, ct);
                    }
                    else if (!activeTaskInSameBlock)
                    {
                        await RaiseVerifiedAsync(new RaiseAlertCommand(
                            clientId, siteId, "YARD_MOVE_WITHOUT_TASK",
                            ContainerNo: normContainer,
                            YardEventId: ev.Id.ToString(),
                            Location: ev.ParkingSpotName ?? "No task",
                            ActualValue: ev.ParkingSpotName ?? "No task",
                            Gps: gpsStr,
                            EquipmentId: ev.DeviceId,
                            DeviceId: ev.DeviceId,
                            OccurredAt: ev.EventTimestamp,
                            Images: ev.ImageUrls,
                            VerificationSummary: $"Verified {(ev.EventStatus == 1 ? "PICK" : "DROP")} event {ev.Id} has no linked task, no matching active task, no approval, and is not a valid same-block shuffle.",
                            SourceService: "CFS.YardOps"), stats, ct);
                    }
                }
            }

            // 4e. YARD_RESTRICTED_AREA
            var dropBlock = ExtractBlock(ev.ParkingSpotName);
            if (!string.IsNullOrEmpty(dropBlock) &&
                (restrictedBlocks.Contains(dropBlock) || restrictedZones.Contains(dropBlock)))
            {
                await RaiseVerifiedAsync(new RaiseAlertCommand(
                    clientId, siteId, "YARD_RESTRICTED_AREA",
                    ContainerNo: normContainer,
                    YardEventId: ev.Id.ToString(),
                    Location: ev.ParkingSpotName,
                    ActualValue: ev.ParkingSpotName,
                    Gps: gpsStr,
                    EquipmentId: ev.DeviceId,
                    OccurredAt: ev.EventTimestamp,
                    Images: ev.ImageUrls,
                    VerificationSummary: $"Verified container moved into restricted/secluded block '{dropBlock}' ({ev.ParkingSpotName}).",
                    SourceService: "CFS.YardOps"), stats, ct);
            }

            // 4f. YARD_AFTER_HOURS_MOVE — high-risk or longstanding container moved at night/holiday without approval
            var isWorkingHours = RecordDeviceHeartbeatCommandHandler.IsWithinWorkingHours(ev.EventTimestamp, settings);
            if (!isWorkingHours && !string.IsNullOrEmpty(normContainer))
            {
                var isHeld = activeHolds.ContainsKey(normContainer);
                invByContainer.TryGetValue(normContainer, out var inv);
                var isHazardous = inv?.Hazardous == true;
                var isLongstanding = inv?.GateInAt is not null && (ev.EventTimestamp - inv.GateInAt.Value).TotalDays >= longstandingDays;
                var isApproved = approvedMoves.Any(a =>
                    string.Equals(Iso6346CheckDigitValidator.Normalize(a.ContainerNo), normContainer, StringComparison.OrdinalIgnoreCase));

                if ((isHeld || isHazardous || isLongstanding) && !isApproved)
                {
                    var riskTag = isHeld ? "held" : isHazardous ? "hazardous" : $"longstanding ({(ev.EventTimestamp - inv!.GateInAt!.Value).TotalDays:F0}d)";
                    await RaiseVerifiedAsync(new RaiseAlertCommand(
                        clientId, siteId, "YARD_AFTER_HOURS_MOVE",
                        ContainerNo: normContainer,
                        YardEventId: ev.Id.ToString(),
                        Location: ev.ParkingSpotName,
                        Gps: gpsStr,
                        EquipmentId: ev.DeviceId,
                        ActualValue: $"{riskTag} moved at {ev.EventTimestamp:O}",
                        OccurredAt: ev.EventTimestamp,
                        Images: ev.ImageUrls,
                        VerificationSummary: $"Verified unapproved after-hours move of {riskTag} container {normContainer}.",
                        SourceService: "CFS.YardOps"), stats, ct);
                }
            }
        }

        // 4g. YARD_PICK_NOT_DROPPED — PICK event with no subsequent DROP within set time (excluding gated-out containers)
        foreach (var (containerNo, cEvents) in eventsByContainer)
        {
            if (string.IsNullOrWhiteSpace(containerNo)) continue;
            var latest = cEvents[^1];
            if (latest.EventStatus != 1 || latest.IsGateOut) continue;

            if (invByContainer.TryGetValue(containerNo, out var inv) && inv.GateOutAt.HasValue && inv.GateOutAt.Value >= latest.EventTimestamp)
            {
                continue;
            }

            var elapsedMinutes = (now - latest.EventTimestamp).TotalMinutes;
            if (elapsedMinutes >= pickNotDroppedMinutes)
            {
                await RaiseVerifiedAsync(new RaiseAlertCommand(
                    clientId, siteId, "YARD_PICK_NOT_DROPPED",
                    ContainerNo: containerNo,
                    YardEventId: latest.Id.ToString(),
                    EquipmentId: latest.DeviceId,
                    ExpectedValue: $"Drop within {pickNotDroppedMinutes:F0}m",
                    ActualValue: $"Unmatched PICK for {elapsedMinutes:F0}m",
                    OccurredAt: latest.EventTimestamp,
                    VerificationSummary: $"Verified PICK event {latest.Id} has no subsequent DROP after {elapsedMinutes:F0}m (and container not gated out).",
                    SourceService: "CFS.YardOps",
                    EffectiveTriggerAt: latest.EventTimestamp.AddMinutes(pickNotDroppedMinutes)), stats, ct);
            }
        }

        // 4h. YARD_POSITION_MISMATCH — actual YardOps placement differs from Gate Inventory recorded position
        foreach (var (containerNo, placement) in placementByContainer)
        {
            if (!invByContainer.TryGetValue(containerNo, out var inv)) continue;
            if (inv.GateOutAt.HasValue || string.Equals(inv.CurrentLocation, "Gated Out", StringComparison.OrdinalIgnoreCase)) continue;
            if (string.IsNullOrWhiteSpace(inv.Block) && string.IsNullOrWhiteSpace(inv.Bay)) continue;

            var invBayOrBlock = (inv.Block ?? inv.Bay ?? string.Empty).Trim();
            var invTier = (inv.Tier ?? string.Empty).Trim();
            var actualBay = placement.Bay.Trim();
            var actualTier = placement.Tier.ToString();

            var bayMismatch = !string.IsNullOrEmpty(invBayOrBlock) && !string.Equals(invBayOrBlock, actualBay, StringComparison.OrdinalIgnoreCase);
            var tierMismatch = !string.IsNullOrEmpty(invTier) &&
                               !string.Equals(invTier.TrimStart('T', 't'), actualTier, StringComparison.OrdinalIgnoreCase);

            if (bayMismatch || tierMismatch)
            {
                var recorded = $"{inv.Block ?? inv.Bay}-{inv.Row ?? "?"}-T{inv.Tier ?? "?"}";
                await RaiseVerifiedAsync(new RaiseAlertCommand(
                    clientId, siteId, "YARD_POSITION_MISMATCH",
                    ContainerNo: containerNo,
                    ExpectedValue: recorded,
                    ActualValue: placement.ParkingLocation,
                    Location: placement.ParkingLocation,
                    OccurredAt: placement.PlacedAt,
                    VerificationSummary: $"Verified YardOps active placement '{placement.ParkingLocation}' != Inventory recorded position '{recorded}'.",
                    SourceService: "CFS.YardOps"), stats, ct);
            }
        }
    }

    // =========================================================================
    // 5. STACKER OPERATOR
    // =========================================================================
    private async Task EvaluateOperatorAsync(
        Guid clientId,
        Guid siteId,
        YardOpsEvaluationSnapshot yard,
        Dictionary<string, List<ActiveHoldSummary>> activeHolds,
        EvaluationStats stats,
        CancellationToken ct)
    {
        var tasksById = yard.Tasks.ToDictionary(t => t.Id, StringComparer.OrdinalIgnoreCase);

        foreach (var ev in yard.YardEvents)
        {
            var normContainer = Iso6346CheckDigitValidator.Normalize(ev.ContainerNumber);
            YardTaskSnapshot? linkedTask = !string.IsNullOrWhiteSpace(ev.TaskId) && tasksById.TryGetValue(ev.TaskId, out var t) ? t : null;

            // 5a. OPERATOR_HELD_CONTAINER
            if (!string.IsNullOrWhiteSpace(normContainer) && activeHolds.TryGetValue(normContainer, out var holds) && holds.Count > 0)
            {
                var holdSince = holds.Min(h => h.PlacedAt);
                if (ev.EventTimestamp >= holdSince)
                {
                    await RaiseVerifiedAsync(new RaiseAlertCommand(
                        clientId, siteId, "OPERATOR_HELD_CONTAINER",
                        ContainerNo: normContainer,
                        TaskId: linkedTask?.Id,
                        YardEventId: ev.Id.ToString(),
                        HoldId: holds[0].Ref,
                        OperatorId: linkedTask?.OperatorId,
                        EquipmentId: ev.DeviceId,
                        Location: ev.ParkingSpotName,
                        OccurredAt: ev.EventTimestamp,
                        Images: ev.ImageUrls,
                        VerificationSummary: $"Verified equipment '{ev.DeviceId}' handled held container {normContainer} (Hold: {holds[0].Type} {holds[0].Ref}).",
                        SourceService: "CFS.YardOps"), stats, ct);
                }
            }

            if (linkedTask is not null)
            {
                // 5b. OPERATOR_WRONG_CONTAINER
                var taskContainer = Iso6346CheckDigitValidator.Normalize(linkedTask.ContainerNo);
                if (!string.IsNullOrWhiteSpace(taskContainer) &&
                    !string.IsNullOrWhiteSpace(normContainer) &&
                    !string.Equals(taskContainer, normContainer, StringComparison.OrdinalIgnoreCase))
                {
                    await RaiseVerifiedAsync(new RaiseAlertCommand(
                        clientId, siteId, "OPERATOR_WRONG_CONTAINER",
                        ContainerNo: normContainer,
                        TaskId: linkedTask.Id,
                        YardEventId: ev.Id.ToString(),
                        ExpectedValue: taskContainer,
                        ActualValue: normContainer,
                        OperatorId: linkedTask.OperatorId,
                        EquipmentId: ev.DeviceId,
                        Location: ev.ParkingSpotName,
                        OccurredAt: ev.EventTimestamp,
                        Images: ev.ImageUrls,
                        VerificationSummary: $"Verified picked container '{normContainer}' != task {linkedTask.Id} container '{taskContainer}'.",
                        SourceService: "CFS.YardOps"), stats, ct);
                }

                // 5d. OPERATOR_WRONG_EQUIPMENT
                if (!string.IsNullOrWhiteSpace(linkedTask.EquipmentId) &&
                    !string.IsNullOrWhiteSpace(ev.DeviceId) &&
                    !string.Equals(linkedTask.EquipmentId.Trim(), ev.DeviceId.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    await RaiseVerifiedAsync(new RaiseAlertCommand(
                        clientId, siteId, "OPERATOR_WRONG_EQUIPMENT",
                        ContainerNo: normContainer,
                        TaskId: linkedTask.Id,
                        YardEventId: ev.Id.ToString(),
                        ExpectedValue: linkedTask.EquipmentId,
                        ActualValue: ev.DeviceId,
                        OperatorId: linkedTask.OperatorId,
                        EquipmentId: ev.DeviceId,
                        OccurredAt: ev.EventTimestamp,
                        VerificationSummary: $"Verified yard event equipment '{ev.DeviceId}' != assigned task equipment '{linkedTask.EquipmentId}'.",
                        SourceService: "CFS.YardOps"), stats, ct);
                }
            }
        }

        // 5c. OPERATOR_MOVE_REQUEST — pending manual move approvals
        foreach (var approval in yard.Approvals.Where(a => string.Equals(a.Status, "PENDING", StringComparison.OrdinalIgnoreCase)))
        {
            await RaiseVerifiedAsync(new RaiseAlertCommand(
                clientId, siteId, "OPERATOR_MOVE_REQUEST",
                ContainerNo: Iso6346CheckDigitValidator.Normalize(approval.ContainerNo),
                TaskId: approval.TaskId,
                OperatorId: approval.RequestedBy,
                ExpectedValue: approval.FromSlot,
                ActualValue: approval.ToSlot,
                Location: approval.ToSlot,
                OccurredAt: approval.CreatedAt,
                Description: $"Operator {approval.RequestedBy} requested manual move of {approval.ContainerNo} from {approval.FromSlot} to {approval.ToSlot}: {approval.Reason}",
                VerificationSummary: $"Verified pending task_approval {approval.Id} awaiting supervisor decision.",
                SourceService: "CFS.YardOps",
                DeduplicationEntityOverride: $"APR:{approval.Id}"), stats, ct);
        }
    }

    // =========================================================================
    // 6. CUSTOMS HOLDS
    // =========================================================================
    private async Task EvaluateHoldsAsync(
        Guid clientId,
        Guid siteId,
        GateEvaluationSnapshot? gate,
        YardOpsEvaluationSnapshot? yard,
        SiteAlertSettings settings,
        DateTimeOffset lookbackSince,
        EvaluationStats stats,
        CancellationToken ct)
    {
        var holdZones = AlertMapper.DeserializeStringList(settings.HoldZonesJson)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var holdZoneBlocks = yard?.Zones
            .Where(z =>
                holdZones.Contains(z.ZoneId) ||
                holdZones.Contains(z.ZoneName) ||
                holdZones.Contains(z.CategoryCode) ||
                z.CategoryName.Contains("HOLD", StringComparison.OrdinalIgnoreCase))
            .SelectMany(z => z.Blocks)
            .ToHashSet(StringComparer.OrdinalIgnoreCase)
            ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var placementByContainer = yard?.ActivePlacements
            .GroupBy(p => Iso6346CheckDigitValidator.Normalize(p.ContainerNumber))
            .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.PlacedAt).First())
            ?? new Dictionary<string, YardPlacementSnapshot>();

        var invByContainer = gate?.InventoryContainers
            .GroupBy(c => Iso6346CheckDigitValidator.Normalize(c.ContainerNo))
            .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.CreatedAt).First())
            ?? new Dictionary<string, GateInventoryContainerSnapshot>();

        var approvedContainers = yard?.Approvals
            .Where(a => string.Equals(a.Status, "APPROVED", StringComparison.OrdinalIgnoreCase))
            .Select(a => Iso6346CheckDigitValidator.Normalize(a.ContainerNo))
            .ToHashSet(StringComparer.OrdinalIgnoreCase)
            ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (gate is null) return;

        foreach (var hold in gate.Holds)
        {
            var normContainer = Iso6346CheckDigitValidator.Normalize(hold.ContainerNo);

            // 6a. HOLD_PLACED
            if (string.Equals(hold.Status, "Active", StringComparison.OrdinalIgnoreCase) && hold.CreatedAt >= lookbackSince)
            {
                await RaiseVerifiedAsync(new RaiseAlertCommand(
                    clientId, siteId, "HOLD_PLACED",
                    ContainerNo: normContainer,
                    HoldId: hold.Ref,
                    UserId: hold.CreatedBy,
                    ActualValue: $"{hold.Type}: {hold.Reason}",
                    OccurredAt: hold.CreatedAt,
                    VerificationSummary: $"Verified active regulatory hold '{hold.Ref}' placed by {hold.CreatedBy}.",
                    SourceService: "CFS.Gate",
                    DeduplicationEntityOverride: $"H:{hold.Id}"), stats, ct);
            }

            // 6b. HOLD_RELEASED
            if (string.Equals(hold.Status, "Released", StringComparison.OrdinalIgnoreCase) &&
                hold.ReleasedAt.HasValue && hold.ReleasedAt.Value >= lookbackSince)
            {
                await RaiseVerifiedAsync(new RaiseAlertCommand(
                    clientId, siteId, "HOLD_RELEASED",
                    ContainerNo: normContainer,
                    HoldId: hold.Ref,
                    UserId: hold.ReleasedBy,
                    ActualValue: $"Released by {hold.ReleasedBy}",
                    OccurredAt: hold.ReleasedAt.Value,
                    VerificationSummary: $"Verified hold '{hold.Ref}' released at {hold.ReleasedAt.Value:O}.",
                    SourceService: "CFS.Gate",
                    DeduplicationEntityOverride: $"HR:{hold.Id}"), stats, ct);
            }

            if (!string.Equals(hold.Status, "Active", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            // 6c. HOLD_MOVE_ATTEMPT — unauthorized move after hold placement
            var unauthorizedMove = yard?.YardEvents.FirstOrDefault(e =>
                string.Equals(Iso6346CheckDigitValidator.Normalize(e.ContainerNumber), normContainer, StringComparison.OrdinalIgnoreCase) &&
                e.EventTimestamp >= hold.CreatedAt &&
                !approvedContainers.Contains(normContainer));

            if (unauthorizedMove is not null)
            {
                await RaiseVerifiedAsync(new RaiseAlertCommand(
                    clientId, siteId, "HOLD_MOVE_ATTEMPT",
                    ContainerNo: normContainer,
                    HoldId: hold.Ref,
                    YardEventId: unauthorizedMove.Id.ToString(),
                    EquipmentId: unauthorizedMove.DeviceId,
                    Location: unauthorizedMove.ParkingSpotName,
                    OccurredAt: unauthorizedMove.EventTimestamp,
                    Images: unauthorizedMove.ImageUrls,
                    VerificationSummary: $"Verified held container {normContainer} moved at {unauthorizedMove.EventTimestamp:O} after hold {hold.Ref} placed without approved authority.",
                    SourceService: "CFS.YardOps"), stats, ct);
            }

            // 6d. HOLD_NOT_IN_ZONE — seized/detained/high-risk/customs container outside Hold Zone
            var isHighRiskHold = hold.Type.Contains("Seiz", StringComparison.OrdinalIgnoreCase) ||
                                 hold.Type.Contains("Detain", StringComparison.OrdinalIgnoreCase) ||
                                 hold.Type.Contains("Customs", StringComparison.OrdinalIgnoreCase) ||
                                 hold.Type.Contains("Risk", StringComparison.OrdinalIgnoreCase);

            if (isHighRiskHold)
            {
                placementByContainer.TryGetValue(normContainer, out var placement);
                invByContainer.TryGetValue(normContainer, out var inv);

                if (inv?.GateOutAt.HasValue == true) continue;

                var currentZone = inv?.Zone;
                var currentBlock = placement?.Bay ?? inv?.Block;
                var inHoldZone = (!string.IsNullOrWhiteSpace(currentZone) &&
                                  (holdZones.Contains(currentZone) || currentZone.Contains("HOLD", StringComparison.OrdinalIgnoreCase))) ||
                                 (!string.IsNullOrWhiteSpace(currentBlock) &&
                                  (holdZoneBlocks.Contains(currentBlock) || holdZones.Contains(currentBlock)));

                if (!inHoldZone && (!string.IsNullOrWhiteSpace(currentBlock) || !string.IsNullOrWhiteSpace(currentZone)))
                {
                    await RaiseVerifiedAsync(new RaiseAlertCommand(
                        clientId, siteId, "HOLD_NOT_IN_ZONE",
                        ContainerNo: normContainer,
                        HoldId: hold.Ref,
                        ExpectedValue: "Hold Zone",
                        ActualValue: placement?.ParkingLocation ?? currentZone ?? currentBlock,
                        Location: placement?.ParkingLocation ?? currentZone ?? currentBlock,
                        OccurredAt: hold.CreatedAt,
                        VerificationSummary: $"Verified {hold.Type} container {normContainer} is located at '{placement?.ParkingLocation ?? currentBlock}' outside configured Hold Zone.",
                        SourceService: "CFS.Gate"), stats, ct);
                }
            }
        }

        // 6e. HOLD_RELEASE_DENIED from inventory audit logs
        foreach (var audit in gate.InventoryAudits.Where(a =>
                     a.Action.Contains("HOLD", StringComparison.OrdinalIgnoreCase) &&
                     (a.Action.Contains("DENIED", StringComparison.OrdinalIgnoreCase) ||
                      a.Action.Contains("REJECT", StringComparison.OrdinalIgnoreCase))))
        {
            await RaiseVerifiedAsync(new RaiseAlertCommand(
                clientId, siteId, "HOLD_RELEASE_DENIED",
                ContainerNo: Iso6346CheckDigitValidator.Normalize(audit.ContainerNo),
                UserId: audit.Actor,
                ActualValue: audit.Text,
                OccurredAt: audit.At,
                VerificationSummary: $"Verified denied hold release audit entry {audit.Id} by actor '{audit.Actor}'.",
                SourceService: "CFS.Gate"), stats, ct);
        }
    }

    // =========================================================================
    // 7. INVENTORY AND DWELL MONITORING
    // =========================================================================
    private async Task EvaluateInventoryAndDwellAsync(
        Guid clientId,
        Guid siteId,
        GateEvaluationSnapshot gate,
        YardOpsEvaluationSnapshot? yard,
        IReadOnlyDictionary<string, EffectiveAlertRule> rules,
        DateTimeOffset now,
        EvaluationStats stats,
        CancellationToken ct)
    {
        var dwellOverDays = rules.TryGetValue("DWELL_OVER_30_DAYS", out var overRule) && overRule.ThresholdValue.HasValue
            ? overRule.ThresholdValue.Value
            : 30.0;
        var dwellNearDays = rules.TryGetValue("DWELL_NEAR_30_DAYS", out var nearRule) && nearRule.ThresholdValue.HasValue
            ? nearRule.ThresholdValue.Value
            : 25.0;

        var activeContainers = gate.InventoryContainers
            .Where(c => !c.GateOutAt.HasValue && !string.Equals(c.CurrentLocation, "Gated Out", StringComparison.OrdinalIgnoreCase))
            .ToList();

        // 7a. DWELL_OVER_30_DAYS & 7b. DWELL_NEAR_30_DAYS
        foreach (var c in activeContainers)
        {
            if (!c.GateInAt.HasValue) continue;
            var dwellDays = (now - c.GateInAt.Value).TotalDays;
            var normContainer = Iso6346CheckDigitValidator.Normalize(c.ContainerNo);

            if (dwellDays > dwellOverDays)
            {
                await RaiseVerifiedAsync(new RaiseAlertCommand(
                    clientId, siteId, "DWELL_OVER_30_DAYS",
                    ContainerNo: normContainer,
                    CustomerName: c.CustomerName,
                    ExpectedValue: $"<= {dwellOverDays:F0} days",
                    ActualValue: $"{dwellDays:F1} days",
                    Location: c.Block is not null ? $"{c.Block}-{c.Row}-{c.Bay}-{c.Tier}" : c.CurrentLocation,
                    OccurredAt: c.GateInAt.Value.AddDays(dwellOverDays),
                    VerificationSummary: $"Verified active in-yard container {normContainer} dwell is {dwellDays:F1} days (> {dwellOverDays:F0}d limit, GateInAt={c.GateInAt.Value:O}).",
                    SourceService: "CFS.Gate"), stats, ct);
            }
            else if (dwellDays >= dwellNearDays)
            {
                await RaiseVerifiedAsync(new RaiseAlertCommand(
                    clientId, siteId, "DWELL_NEAR_30_DAYS",
                    ContainerNo: normContainer,
                    CustomerName: c.CustomerName,
                    ExpectedValue: $"< {dwellOverDays:F0} days",
                    ActualValue: $"{dwellDays:F1} days",
                    Location: c.Block is not null ? $"{c.Block}-{c.Row}-{c.Bay}-{c.Tier}" : c.CurrentLocation,
                    OccurredAt: now,
                    VerificationSummary: $"Verified active in-yard container {normContainer} dwell is {dwellDays:F1} days (>= {dwellNearDays:F0}d warning threshold).",
                    SourceService: "CFS.Gate",
                    EffectiveTriggerAt: c.GateInAt.Value.AddDays(dwellNearDays)), stats, ct);
            }
        }

        // 7c. INVENTORY_DUPLICATE — active container appears more than once in inventory OR placements
        var duplicateInventory = activeContainers
            .GroupBy(c => Iso6346CheckDigitValidator.Normalize(c.ContainerNo))
            .Where(g => !string.IsNullOrWhiteSpace(g.Key) && g.Count() > 1);

        foreach (var dup in duplicateInventory)
        {
            await RaiseVerifiedAsync(new RaiseAlertCommand(
                clientId, siteId, "INVENTORY_DUPLICATE",
                ContainerNo: dup.Key,
                ExpectedValue: "1 active record",
                ActualValue: $"{dup.Count()} active inventory records",
                VerificationSummary: $"Verified {dup.Count()} active non-gated-out inventory records exist for container {dup.Key}.",
                SourceService: "CFS.Gate",
                EffectiveTriggerAt: dup.Max(c => c.CreatedAt)), stats, ct);
        }

        if (yard is not null)
        {
            var duplicatePlacements = yard.ActivePlacements
                .GroupBy(p => Iso6346CheckDigitValidator.Normalize(p.ContainerNumber))
                .Where(g => !string.IsNullOrWhiteSpace(g.Key) && g.Count() > 1);

            foreach (var dup in duplicatePlacements)
            {
                await RaiseVerifiedAsync(new RaiseAlertCommand(
                    clientId, siteId, "INVENTORY_DUPLICATE",
                    ContainerNo: dup.Key,
                    ExpectedValue: "1 active yard placement",
                    ActualValue: string.Join(", ", dup.Select(p => p.ParkingLocation)),
                    VerificationSummary: $"Verified container {dup.Key} has {dup.Count()} concurrent active placements in CFS.YardOps.",
                    SourceService: "CFS.YardOps",
                    EffectiveTriggerAt: dup.Max(p => p.PlacedAt)), stats, ct);
            }
        }

        // 7d. INVENTORY_MOVE_NO_TASK — inventory_moves without a matching YardOps task or approved reason
        var knownTaskIds = yard?.Tasks.Select(t => t.Id).ToHashSet(StringComparer.OrdinalIgnoreCase)
            ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var move in gate.InventoryMoves)
        {
            var hasTask = !string.IsNullOrWhiteSpace(move.JobId) &&
                          (knownTaskIds.Count == 0
                              ? move.JobId.StartsWith("TSK-", StringComparison.OrdinalIgnoreCase)
                              : knownTaskIds.Contains(move.JobId.Trim()));
            var hasApprovedReason = !string.IsNullOrWhiteSpace(move.Reason) &&
                                    move.Reason.Contains("APPROVED", StringComparison.OrdinalIgnoreCase);

            if (!hasTask && !hasApprovedReason)
            {
                await RaiseVerifiedAsync(new RaiseAlertCommand(
                    clientId, siteId, "INVENTORY_MOVE_NO_TASK",
                    ContainerNo: Iso6346CheckDigitValidator.Normalize(move.ContainerNo),
                    OperatorId: move.Operator,
                    EquipmentId: move.Equipment,
                    ExpectedValue: "Valid YardTask JobId or approved reason",
                    ActualValue: $"JobId='{move.JobId}', To={move.ToBlock}",
                    Location: move.ToBlock,
                    OccurredAt: move.MovedAt,
                    VerificationSummary: $"Verified inventory_move {move.Id} has no matching yard task and no approved reason.",
                    SourceService: "CFS.Gate"), stats, ct);
            }
        }

        // 7e. INVENTORY_RECORD_EDITED — container/seal/hold edited after validation
        foreach (var audit in gate.InventoryAudits.Where(a =>
                     a.Action.Contains("EDIT", StringComparison.OrdinalIgnoreCase) ||
                     a.Action.Contains("CORRECT", StringComparison.OrdinalIgnoreCase) ||
                     a.Action.Contains("UPDATE", StringComparison.OrdinalIgnoreCase)))
        {
            await RaiseVerifiedAsync(new RaiseAlertCommand(
                clientId, siteId, "INVENTORY_RECORD_EDITED",
                ContainerNo: Iso6346CheckDigitValidator.Normalize(audit.ContainerNo),
                UserId: audit.Actor,
                ExpectedValue: audit.PreviousContainerNo,
                ActualValue: audit.Text,
                OccurredAt: audit.At,
                VerificationSummary: $"Verified inventory audit edit {audit.Id} ({audit.Action}) by '{audit.Actor}'.",
                SourceService: "CFS.Gate",
                DeduplicationEntityOverride: $"AUD:{audit.Id}"), stats, ct);
        }
    }

    // =========================================================================
    // 8. EQUIPMENT AND SENSOR MASTER
    // =========================================================================
    private async Task EvaluateDevicesAsync(
        Guid clientId,
        Guid siteId,
        GateEvaluationSnapshot? gate,
        YardOpsEvaluationSnapshot? yard,
        IReadOnlyDictionary<string, EffectiveAlertRule> rules,
        SiteAlertSettings settings,
        DateTimeOffset now,
        EvaluationStats stats,
        CancellationToken ct)
    {
        var timeoutSeconds = settings.DeviceOfflineTimeoutSeconds > 0 ? settings.DeviceOfflineTimeoutSeconds : 120;
        var inProgressEquipments = yard?.Tasks
            .Where(t => t.Status is "IN_PROGRESS" or "PICKUP_DONE" or "ARRIVED_AT_PICKUP" && !string.IsNullOrWhiteSpace(t.EquipmentId))
            .Select(t => t.EquipmentId!.Trim())
            .ToHashSet(StringComparer.OrdinalIgnoreCase)
            ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var devices = await db.DeviceStatuses
            .Where(d => d.ClientId == clientId && d.SiteId == siteId)
            .ToListAsync(ct);

        var newlyOfflineDevices = new List<DeviceStatusRecord>();

        foreach (var device in devices)
        {
            // Maintenance overdue check
            if (device.Status == DeviceStatus.Maintenance)
            {
                if (device.MaintenanceEndsAt.HasValue && now > device.MaintenanceEndsAt.Value)
                {
                    await RaiseVerifiedAsync(new RaiseAlertCommand(
                        clientId, siteId, "DEVICE_MAINTENANCE_OVERDUE",
                        DeviceId: device.DeviceId,
                        EquipmentId: device.GateOrEquipment,
                        Location: device.GateOrEquipment,
                        ExpectedValue: device.MaintenanceEndsAt.Value.ToString("O"),
                        ActualValue: $"Overdue by {(now - device.MaintenanceEndsAt.Value).TotalMinutes:F0}m",
                        OccurredAt: device.MaintenanceEndsAt.Value,
                        VerificationSummary: $"Verified device '{device.DeviceId}' still in Maintenance past planned end {device.MaintenanceEndsAt.Value:O}.",
                        SourceService: "CFS.Alerts.Devices"), stats, ct);
                }
                continue;
            }

            // Heartbeat timeout -> Offline transition
            if (device.Status is DeviceStatus.Online or DeviceStatus.Degraded &&
                (now - device.LastSeenAt).TotalSeconds > timeoutSeconds)
            {
                var prev = device.Status;
                var openHist = await db.DeviceStatusHistory
                    .Where(h => h.ClientId == clientId && h.SiteId == siteId && h.DeviceId == device.DeviceId && h.EndedAt == null)
                    .OrderByDescending(h => h.StartedAt)
                    .FirstOrDefaultAsync(ct);
                if (openHist is not null) openHist.EndedAt = now;

                device.Status = DeviceStatus.Offline;
                device.Health = DeviceHealth.Critical;
                device.StatusChangedAt = now;
                device.Reason = $"No heartbeat for {(now - device.LastSeenAt).TotalSeconds:F0}s (limit {timeoutSeconds}s)";
                device.ChangedBy = "SYSTEM";
                device.UpdatedAt = now;

                await db.DeviceStatusHistory.AddAsync(new DeviceStatusHistory
                {
                    ClientId = clientId,
                    SiteId = siteId,
                    DeviceId = device.DeviceId,
                    PreviousStatus = prev,
                    NewStatus = DeviceStatus.Offline,
                    Health = DeviceHealth.Critical,
                    StartedAt = now,
                    Reason = device.Reason,
                    ChangedBy = "SYSTEM"
                }, ct);

                newlyOfflineDevices.Add(device);
            }
        }

        if (newlyOfflineDevices.Count > 0)
        {
            await db.SaveChangesAsync(ct);

            foreach (var d in newlyOfflineDevices)
            {
                await realtime.DispatchDeviceStatusChangedAsync(
                    new DeviceStatusChangedEventDto(clientId, siteId, AlertMapper.ToDeviceDto(d), "Online", null),
                    ct);
            }
        }

        // Group offline devices by GateOrEquipment to detect DEVICE_NETWORK_DOWN (PDF p.10: "Raise one alert for the group")
        var networkDownThreshold = rules.TryGetValue("DEVICE_NETWORK_DOWN", out var netRule) && netRule.ThresholdValue.HasValue
            ? (int)netRule.ThresholdValue.Value
            : 2;

        var offlineGroups = devices
            .Where(d => d.Status == DeviceStatus.Offline)
            .GroupBy(d => d.GateOrEquipment, StringComparer.OrdinalIgnoreCase);

        foreach (var group in offlineGroups)
        {
            var offlineList = group.ToList();
            if (offlineList.Count >= networkDownThreshold)
            {
                await RaiseVerifiedAsync(new RaiseAlertCommand(
                    clientId, siteId, "DEVICE_NETWORK_DOWN",
                    EquipmentId: group.Key,
                    Location: group.Key,
                    ActualValue: $"{offlineList.Count} devices offline: {string.Join(", ", offlineList.Select(x => x.DeviceId))}",
                    VerificationSummary: $"Verified {offlineList.Count} devices at '{group.Key}' are simultaneously offline (>= {networkDownThreshold} threshold).",
                    SourceService: "CFS.Alerts.Devices",
                    DeduplicationEntityOverride: $"NET:{group.Key.ToUpperInvariant()}"), stats, ct);
            }
            else
            {
                foreach (var d in offlineList)
                {
                    var offlineCode = AlertCatalog.OfflineCodeForDeviceType(d.Type);
                    await RaiseVerifiedAsync(new RaiseAlertCommand(
                        clientId, siteId, offlineCode,
                        DeviceId: d.DeviceId,
                        EquipmentId: d.GateOrEquipment,
                        Location: d.GateOrEquipment,
                        ActualValue: $"Last seen {d.LastSeenAt:O}",
                        OccurredAt: d.StatusChangedAt,
                        VerificationSummary: $"Verified device '{d.DeviceId}' ({d.Type}) missed heartbeat for > {timeoutSeconds}s.",
                        SourceService: "CFS.Alerts.Devices"), stats, ct);
                }
            }

            // DEVICE_OFF_DURING_TASK (CRITICAL) if any stacker device on an equipment with an IN_PROGRESS task is offline
            if (inProgressEquipments.Contains(group.Key))
            {
                var first = offlineList[0];
                await RaiseVerifiedAsync(new RaiseAlertCommand(
                    clientId, siteId, "DEVICE_OFF_DURING_TASK",
                    DeviceId: first.DeviceId,
                    EquipmentId: group.Key,
                    Location: group.Key,
                    ActualValue: $"{offlineList.Count} stacker device(s) offline during active task",
                    OccurredAt: first.StatusChangedAt,
                    VerificationSummary: $"Verified stacker device(s) at '{group.Key}' went offline while an IN_PROGRESS task is assigned in CFS.YardOps.",
                    SourceService: "CFS.Alerts.Devices"), stats, ct);
            }
        }

        // Cross-verify Gate camera telemetry from cfs_gate.device table
        if (gate is not null)
        {
            var latestByGateDeviceLocation = gate.DeviceTelemetry
                .GroupBy(t => new
                {
                    DeviceId = t.DeviceId.Trim().ToUpperInvariant(),
                    Location = t.Location.Trim().ToUpperInvariant()
                })
                .Select(g => g.OrderByDescending(x => x.Timestamp).ThenByDescending(x => x.ReceivedAt).First());

            foreach (var tel in latestByGateDeviceLocation)
            {
                if (tel.CamerasOff > 0)
                {
                    var eventKey = !string.IsNullOrWhiteSpace(tel.EventId)
                        ? $"DEV_EVT:{tel.EventId.Trim()}"
                        : $"DEV_TS:{tel.DeviceId.Trim()}:{tel.Location.Trim()}:{tel.Timestamp.ToUnixTimeMilliseconds()}";

                    await RaiseVerifiedAsync(new RaiseAlertCommand(
                        clientId, siteId, "DEVICE_GATE_CAMERA_OFFLINE",
                        DeviceId: tel.DeviceId,
                        Location: tel.Location,
                        ExpectedValue: $"{tel.TotalCameras} cameras online",
                        ActualValue: $"{tel.CamerasOff} of {tel.TotalCameras} camera(s) offline",
                        OccurredAt: tel.Timestamp,
                        VerificationSummary: $"Verified cfs_gate.device telemetry reports {tel.CamerasOff} camera(s) off at {tel.Location}.",
                        SourceService: "CFS.Gate",
                        DeduplicationEntityOverride: eventKey,
                        DeduplicateBySourceEvent: true), stats, ct);
                }
            }
        }

        // Cross-verify YardOps yard_events GPS accuracy/fix and device clock drift
        if (yard is not null)
        {
            var maxAccuracy = rules.TryGetValue("DEVICE_GPS_POOR_FIX", out var gpsRule) && gpsRule.ThresholdValue.HasValue
                ? gpsRule.ThresholdValue.Value
                : 2.0;
            var maxClockSkew = rules.TryGetValue("DEVICE_TIME_NOT_SYNCED", out var clkRule) && clkRule.ThresholdValue.HasValue
                ? clkRule.ThresholdValue.Value
                : 60.0;

            foreach (var ev in yard.YardEvents)
            {
                var poorFix = (!string.IsNullOrWhiteSpace(ev.FixType) &&
                               !ev.FixType.Contains("RTK", StringComparison.OrdinalIgnoreCase) &&
                               !string.Equals(ev.FixType, "FIX", StringComparison.OrdinalIgnoreCase)) ||
                              (ev.AccuracyMeters.HasValue && ev.AccuracyMeters.Value > maxAccuracy);

                if (poorFix)
                {
                    await RaiseVerifiedAsync(new RaiseAlertCommand(
                        clientId, siteId, "DEVICE_GPS_POOR_FIX",
                        ContainerNo: Iso6346CheckDigitValidator.Normalize(ev.ContainerNumber),
                        YardEventId: ev.Id.ToString(),
                        DeviceId: ev.DeviceId,
                        EquipmentId: ev.DeviceId,
                        ExpectedValue: $"RTK fix, <= {maxAccuracy}m",
                        ActualValue: $"Fix={ev.FixType ?? "n/a"}, Accuracy={ev.AccuracyMeters?.ToString("F2") ?? "n/a"}m",
                        OccurredAt: ev.EventTimestamp,
                        VerificationSummary: $"Verified yard_event {ev.Id} GPS fix/accuracy exceeded threshold.",
                        SourceService: "CFS.YardOps",
                        DeduplicationEntityOverride: $"D:{ev.DeviceId}"), stats, ct);
                }

                var skewSeconds = Math.Abs((ev.CreatedAt - ev.CapturedAt).TotalSeconds);
                if (skewSeconds > maxClockSkew && skewSeconds < 86400 * 7)
                {
                    await RaiseVerifiedAsync(new RaiseAlertCommand(
                        clientId, siteId, "DEVICE_TIME_NOT_SYNCED",
                        DeviceId: ev.DeviceId,
                        EquipmentId: ev.DeviceId,
                        ExpectedValue: $"<= {maxClockSkew:F0}s skew",
                        ActualValue: $"{skewSeconds:F0}s clock drift",
                        OccurredAt: ev.CapturedAt,
                        VerificationSummary: $"Verified device '{ev.DeviceId}' captured_at differs from server created_at by {skewSeconds:F0}s.",
                        SourceService: "CFS.YardOps"), stats, ct);
                }
            }
        }
    }

    // =========================================================================
    // 9. USERS, ROLES, SECURITY AND REPEATED PATTERN ANALYSIS
    // =========================================================================
    private async Task EvaluateSecurityAndPatternsAsync(
        Guid clientId,
        Guid siteId,
        AdminEvaluationSnapshot? admin,
        IReadOnlyDictionary<string, EffectiveAlertRule> rules,
        DateTimeOffset now,
        EvaluationStats stats,
        CancellationToken ct)
    {
        if (admin is not null)
        {
            var authFailThreshold = rules.TryGetValue("AUTH_REPEATED_FAILURE", out var afRule) && afRule.ThresholdValue.HasValue
                ? (int)afRule.ThresholdValue.Value
                : 5;
            var blockedThreshold = rules.TryGetValue("AUTH_BLOCKED_ACTION", out var baRule) && baRule.ThresholdValue.HasValue
                ? (int)baRule.ThresholdValue.Value
                : 3;

            // 9a. AUTH_REPEATED_FAILURE from Users table lockout/count OR AuditLogs LoginFailed bursts
            foreach (var u in admin.UsersWithFailures.Where(u => u.FailedLoginCount >= authFailThreshold || (u.LockoutEnd.HasValue && u.LockoutEnd.Value > now)))
            {
                await RaiseVerifiedAsync(new RaiseAlertCommand(
                    clientId, siteId, "AUTH_REPEATED_FAILURE",
                    UserId: u.UserId.ToString(),
                    ExpectedValue: $"< {authFailThreshold} failed attempts",
                    ActualValue: $"User '{u.UserName}' failedLoginCount={u.FailedLoginCount}, lockoutEnd={u.LockoutEnd?.ToString("O") ?? "none"}",
                    VerificationSummary: $"Verified repeated login failures for user '{u.UserName}' in CFS.Admin.",
                    SourceService: "CFS.Admin"), stats, ct);
            }

            var recentWindow = now.AddMinutes(-30);
            var loginFailureGroups = admin.AuditLogs
                .Where(l => string.Equals(l.Action, "LoginFailed", StringComparison.OrdinalIgnoreCase) && l.Timestamp >= recentWindow && l.ActorUserId.HasValue)
                .GroupBy(l => l.ActorUserId!.Value)
                .Where(g => g.Count() >= authFailThreshold);

            foreach (var g in loginFailureGroups)
            {
                await RaiseVerifiedAsync(new RaiseAlertCommand(
                    clientId, siteId, "AUTH_REPEATED_FAILURE",
                    UserId: g.Key.ToString(),
                    ExpectedValue: $"< {authFailThreshold} failed logins in 30m",
                    ActualValue: $"{g.Count()} failed logins in 30m",
                    OccurredAt: g.Max(x => x.Timestamp),
                    VerificationSummary: $"Verified {g.Count()} LoginFailed audit events in CFS.Admin within 30 minutes.",
                    SourceService: "CFS.Admin"), stats, ct);
            }

            // 9b. AUTH_BLOCKED_ACTION
            var blockedGroups = admin.AuditLogs
                .Where(l =>
                    l.Timestamp >= recentWindow &&
                    l.ActorUserId.HasValue &&
                    (l.Action.Contains("Forbidden", StringComparison.OrdinalIgnoreCase) ||
                     l.Action.Contains("Denied", StringComparison.OrdinalIgnoreCase) ||
                     l.Action.Contains("Unauthorized", StringComparison.OrdinalIgnoreCase)))
                .GroupBy(l => l.ActorUserId!.Value)
                .Where(g => g.Count() >= blockedThreshold);

            foreach (var g in blockedGroups)
            {
                await RaiseVerifiedAsync(new RaiseAlertCommand(
                    clientId, siteId, "AUTH_BLOCKED_ACTION",
                    UserId: g.Key.ToString(),
                    ExpectedValue: $"< {blockedThreshold} blocked actions in 30m",
                    ActualValue: $"{g.Count()} unauthorised action attempts",
                    OccurredAt: g.Max(x => x.Timestamp),
                    VerificationSummary: $"Verified {g.Count()} unauthorised/blocked action attempts in CFS.Admin audit logs.",
                    SourceService: "CFS.Admin"), stats, ct);
            }

            // 9c. ROLE_CHANGED
            var roleChanges = admin.AuditLogs.Where(l =>
                l.Action.Contains("Role", StringComparison.OrdinalIgnoreCase) ||
                l.Action.Contains("Permission", StringComparison.OrdinalIgnoreCase) ||
                l.Action.Contains("SystemAdmin", StringComparison.OrdinalIgnoreCase));

            foreach (var rc in roleChanges)
            {
                await RaiseVerifiedAsync(new RaiseAlertCommand(
                    clientId, siteId, "ROLE_CHANGED",
                    UserId: rc.EntityId ?? rc.ActorUserId?.ToString(),
                    ActualValue: $"{rc.Action}: {rc.Detail}",
                    OccurredAt: rc.Timestamp,
                    VerificationSummary: $"Verified CFS.Admin audit log #{rc.Id} ({rc.Action}).",
                    SourceService: "CFS.Admin",
                    DeduplicationEntityOverride: $"ADM_AUDIT:{rc.Id}"), stats, ct);
            }
        }

        // 9d. PATTERN_REPEATED_EXCEPTION — analyze 24h alerts across operator, equipment, customer, gate user
        var patternThreshold = rules.TryGetValue("PATTERN_REPEATED_EXCEPTION", out var patRule) && patRule.ThresholdValue.HasValue
            ? (int)patRule.ThresholdValue.Value
            : 5;
        var since24h = now.AddHours(-24);

        var recentExceptions = await db.Alerts.AsNoTracking()
            .Where(a =>
                a.ClientId == clientId &&
                a.SiteId == siteId &&
                a.RaisedAt >= since24h &&
                a.Code != "PATTERN_REPEATED_EXCEPTION" &&
                a.Level >= AlertLevel.MEDIUM)
            .Select(a => new { a.OperatorId, a.EquipmentId, a.CustomerName, a.UserId, a.Code })
            .ToListAsync(ct);

        await CheckRepeatedActorAsync(clientId, siteId, "Operator",
            recentExceptions.Where(x => !string.IsNullOrWhiteSpace(x.OperatorId)).GroupBy(x => x.OperatorId!, StringComparer.OrdinalIgnoreCase),
            patternThreshold, stats, ct);
        await CheckRepeatedActorAsync(clientId, siteId, "Equipment",
            recentExceptions.Where(x => !string.IsNullOrWhiteSpace(x.EquipmentId)).GroupBy(x => x.EquipmentId!, StringComparer.OrdinalIgnoreCase),
            patternThreshold, stats, ct);
        await CheckRepeatedActorAsync(clientId, siteId, "Customer",
            recentExceptions.Where(x => !string.IsNullOrWhiteSpace(x.CustomerName)).GroupBy(x => x.CustomerName!, StringComparer.OrdinalIgnoreCase),
            patternThreshold, stats, ct);
        await CheckRepeatedActorAsync(clientId, siteId, "GateUser",
            recentExceptions.Where(x => !string.IsNullOrWhiteSpace(x.UserId)).GroupBy(x => x.UserId!, StringComparer.OrdinalIgnoreCase),
            patternThreshold, stats, ct);
    }

    private async Task CheckRepeatedActorAsync<T>(
        Guid clientId,
        Guid siteId,
        string actorKind,
        IEnumerable<IGrouping<string, T>> groups,
        int threshold,
        EvaluationStats stats,
        CancellationToken ct)
    {
        foreach (var g in groups)
        {
            var count = g.Count();
            if (count < threshold) continue;

            await RaiseVerifiedAsync(new RaiseAlertCommand(
                clientId, siteId, "PATTERN_REPEATED_EXCEPTION",
                OperatorId: actorKind == "Operator" ? g.Key : null,
                EquipmentId: actorKind == "Equipment" ? g.Key : null,
                CustomerName: actorKind == "Customer" ? g.Key : null,
                UserId: actorKind == "GateUser" ? g.Key : null,
                ExpectedValue: $"< {threshold} exceptions in 24h",
                ActualValue: $"{actorKind} '{g.Key}' appeared in {count} exceptions in 24h",
                Description: $"{actorKind} '{g.Key}' appeared in {count} medium/high/critical exceptions within the last 24 hours.",
                VerificationSummary: $"Verified {count} distinct exceptions (>= {threshold}) for {actorKind} '{g.Key}' in last 24h.",
                SourceService: "CFS.Alerts.PatternAnalyzer",
                DeduplicationEntityOverride: $"PAT:{actorKind.ToUpperInvariant()}:{g.Key.ToUpperInvariant()}"), stats, ct);
        }
    }

    private async Task<Dictionary<string, List<ActiveHoldSummary>>> BuildActiveHoldsIndexAsync(
        Guid clientId,
        Guid siteId,
        GateEvaluationSnapshot? gate,
        YardOpsEvaluationSnapshot? yard,
        CancellationToken ct)
    {
        var map = new Dictionary<string, List<ActiveHoldSummary>>(StringComparer.OrdinalIgnoreCase);

        void Add(string containerNo, string type, string holdRef, DateTimeOffset placedAt)
        {
            var norm = Iso6346CheckDigitValidator.Normalize(containerNo);
            if (string.IsNullOrEmpty(norm)) return;
            if (!map.TryGetValue(norm, out var list))
            {
                list = [];
                map[norm] = list;
            }
            list.Add(new ActiveHoldSummary(type, holdRef, placedAt));
        }

        if (gate is not null)
        {
            foreach (var h in gate.Holds.Where(x => string.Equals(x.Status, "Active", StringComparison.OrdinalIgnoreCase)))
            {
                Add(h.ContainerNo, h.Type, h.Ref, h.CreatedAt);
            }
        }

        if (yard is not null)
        {
            foreach (var h in yard.YardHolds.Where(x => x.IsActive))
            {
                Add(h.ContainerNo, h.Type, h.Id.ToString(), h.Since);
            }
        }

        var secHolds = await db.SystemSecurityHolds.AsNoTracking()
            .Where(h => h.ClientId == clientId && h.SiteId == siteId && h.Status == SecurityHoldStatus.ACTIVE)
            .ToListAsync(ct);

        foreach (var sh in secHolds)
        {
            Add(sh.ContainerNo, sh.HoldType, sh.TriggeredByAlertNumber ?? sh.Id.ToString(), sh.PlacedAt);
        }

        return map;
    }

    private async Task RaiseVerifiedAsync(RaiseAlertCommand command, EvaluationStats stats, CancellationToken ct)
    {
        if (stats.RealTimeCutoff.HasValue)
        {
            var checkAt = command.EffectiveTriggerAt ?? command.OccurredAt;
            if (checkAt.HasValue)
            {
                if (checkAt.Value < stats.RealTimeCutoff.Value)
                {
                    return;
                }

                var now = DateTimeOffset.UtcNow;
                if (ProcessedRealTimeEvents.Count > 10000)
                {
                    var expireBefore = now.AddHours(-25);
                    foreach (var kv in ProcessedRealTimeEvents)
                    {
                        if (kv.Value < expireBefore)
                        {
                            ProcessedRealTimeEvents.TryRemove(kv.Key, out _);
                        }
                    }
                }

                var eventKey = string.Join('|',
                    command.ClientId.ToString("N"),
                    command.SiteId.ToString("N"),
                    command.Code,
                    command.VisitId ?? string.Empty,
                    command.YardEventId ?? string.Empty,
                    command.TaskId ?? string.Empty,
                    command.HoldId ?? string.Empty,
                    command.ContainerNo ?? string.Empty,
                    command.DeduplicationEntityOverride ?? string.Empty,
                    checkAt.Value.UtcTicks.ToString());

                if (!ProcessedRealTimeEvents.TryAdd(eventKey, now))
                {
                    return;
                }
            }
        }

        var result = await sender.Send(command, ct);
        if (result.Raised) stats.Raised++;
        else if (result.Deduplicated) stats.Updated++;
    }

    private static bool IsUnreadable(string? value) =>
        string.IsNullOrWhiteSpace(value) ||
        string.Equals(value.Trim(), "UNKNOWN", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(value.Trim(), "N/A", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(value.Trim(), "UNREAD", StringComparison.OrdinalIgnoreCase);

    private static bool IsPendingDestination(string? destination) =>
        string.IsNullOrWhiteSpace(destination) ||
        string.Equals(destination.Trim(), "PENDING", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(destination.Trim(), "UNKNOWN", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(destination.Trim(), "TBD", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(destination.Trim(), "UNASSIGNED", StringComparison.OrdinalIgnoreCase);

    private static string NormalizePlate(string? plate) =>
        string.IsNullOrWhiteSpace(plate)
            ? string.Empty
            : new string(plate.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());

    private static string ExtractBlock(string? slot)
    {
        if (string.IsNullOrWhiteSpace(slot)) return string.Empty;
        var trimmed = slot.Trim();
        var dash = trimmed.IndexOf('-');
        return dash > 0 ? trimmed[..dash].ToUpperInvariant() : trimmed.ToUpperInvariant();
    }

    private sealed record ActiveHoldSummary(string Type, string Ref, DateTimeOffset PlacedAt);

    private sealed class EvaluationStats
    {
        public DateTimeOffset? RealTimeCutoff { get; init; }
        public int Raised { get; set; }
        public int Updated { get; set; }
        public int AutoRecovered { get; set; }
    }
}
