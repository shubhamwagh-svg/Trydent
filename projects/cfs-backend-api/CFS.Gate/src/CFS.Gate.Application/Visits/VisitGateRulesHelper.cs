using CFS.Gate.Application.Visits.Dto;
using CFS.Gate.Domain.Entities;

namespace CFS.Gate.Application.Visits;

public static class VisitGateRulesHelper
{
    public const string GateStatusActive = "Active";
    public const string GateStatusPending = "Pending";
    public const string GateStatusReviewed = "Reviewed";
    public const string GateStatusManual = "Manual";

    public const string ExceptionUnmatchedOcr = "unmatchedOcr";
    public const string ExceptionLowConfidence = "lowConfidence";
    public const string ExceptionDamaged = "damaged";
    public const string ExceptionNoGatePass = "noGatePass";
    public const string ExceptionWrongContainer = "wrongContainer";
    public const string ExceptionDocumentMismatch = "documentMismatch";

    public const string SeverityReview = "Review";
    public const string SeverityStop = "Stop";

    public const decimal LowConfidenceThresholdRatio = 0.90m;

    private static readonly HashSet<string> UnreadableTokens = new(StringComparer.OrdinalIgnoreCase)
    {
        "UNKNOWN",
        "UNREAD",
        "N/A",
        "NA",
        "NONE",
        "NULL",
        "-"
    };

    public static string NormalizeIdentifier(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return string.Empty;

        return new string(value.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
    }

    public static bool IsUnreadableIdentifier(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return true;

        var trimmed = value.Trim();
        return UnreadableTokens.Contains(trimmed);
    }

    public static decimal? NormalizeConfidenceRatio(decimal? value)
    {
        if (!value.HasValue)
            return null;

        return value.Value > 1m
            ? Math.Round(value.Value / 100m, 4, MidpointRounding.AwayFromZero)
            : value.Value;
    }

    public static decimal? NormalizeConfidencePercent(decimal? value)
    {
        if (!value.HasValue)
            return null;

        return value.Value <= 1m
            ? Math.Round(value.Value * 100m, 2, MidpointRounding.AwayFromZero)
            : value.Value;
    }

    public static bool IsHumanSetActive(Visit visit)
    {
        if (string.Equals(visit.GateStatus, GateStatusReviewed, StringComparison.OrdinalIgnoreCase))
            return true;

        if (!string.Equals(visit.GateStatus, GateStatusActive, StringComparison.OrdinalIgnoreCase))
            return false;

        if (visit.ReviewedByUserId.HasValue
            || !string.IsNullOrWhiteSpace(visit.ReviewedByUserName)
            || visit.ReviewedAt.HasValue)
        {
            return true;
        }

        return visit.Audits.Any(a =>
            (string.Equals(a.Action, "MARK_ACTIVE", StringComparison.OrdinalIgnoreCase)
             || string.Equals(a.Action, "MANUAL_CORRECTION", StringComparison.OrdinalIgnoreCase))
            && (string.Equals(a.NewStatus, GateStatusActive, StringComparison.OrdinalIgnoreCase)
                || string.Equals(a.NewStatus, GateStatusReviewed, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>
    /// Resolves the target GateStatus on human approval / Mark Active:
    /// both legacy "Active" and new "Reviewed" map to "Reviewed".
    /// </summary>
    public static string ResolveApprovalTargetStatus(string? requestedStatus)
    {
        if (string.IsNullOrWhiteSpace(requestedStatus))
            return GateStatusReviewed;

        var normalized = Visit.NormalizeGateStatus(requestedStatus);
        return string.Equals(normalized, GateStatusActive, StringComparison.OrdinalIgnoreCase)
            ? GateStatusReviewed
            : normalized;
    }

    /// <summary>
    /// Resolves the target GateStatus on PATCH /gate/visits/{id} correction:
    /// "Active" or "Reviewed" -> "Reviewed"; "Pending" -> "Pending"; omitted -> null (keep existing).
    /// </summary>
    public static string? ResolveCorrectionTargetStatus(string? requestedStatus)
    {
        if (string.IsNullOrWhiteSpace(requestedStatus))
            return null;

        var normalized = Visit.NormalizeGateStatus(requestedStatus);
        return string.Equals(normalized, GateStatusActive, StringComparison.OrdinalIgnoreCase)
            ? GateStatusReviewed
            : normalized;
    }

    public static bool AreValidGateStatuses(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return true;

        var parts = raw.Split(',', StringSplitOptions.TrimEntries);
        if (parts.Length == 0 || parts.Any(string.IsNullOrEmpty))
            return false;

        return parts.All(p => Visit.TryNormalizeGateStatus(p, out _));
    }

    public static string ComputeGateStatusOnEvent(
        bool isManualEntry,
        string? detectedContainerNumber,
        decimal? containerConfidence,
        string? detectedTruckNumber,
        decimal? truckConfidence,
        bool damageFlag,
        string? visitContainerNumber = null,
        string? visitTruckNumber = null,
        bool isGateOut = false,
        string? expectedContainerNumber = null,
        string? expectedTruckNumber = null,
        bool alreadyHumanActive = false)
    {
        if (isManualEntry)
            return GateStatusManual;

        if (alreadyHumanActive)
            return GateStatusReviewed;

        if (damageFlag)
            return GateStatusPending;

        if (IsUnreadableIdentifier(detectedContainerNumber))
            return GateStatusPending;

        var containerRatio = NormalizeConfidenceRatio(containerConfidence);
        if (containerRatio.HasValue && containerRatio.Value < LowConfidenceThresholdRatio)
            return GateStatusPending;

        var truckRatio = NormalizeConfidenceRatio(truckConfidence);
        if (truckRatio.HasValue && IsLowTruckConfidence(detectedTruckNumber, truckRatio.Value))
            return GateStatusPending;

        if (!IsUnreadableIdentifier(visitContainerNumber)
            && NormalizeIdentifier(detectedContainerNumber) != NormalizeIdentifier(visitContainerNumber))
        {
            return GateStatusPending;
        }

        if (!IsUnreadableIdentifier(detectedTruckNumber)
            && !IsUnreadableIdentifier(visitTruckNumber)
            && NormalizeIdentifier(detectedTruckNumber) != NormalizeIdentifier(visitTruckNumber))
        {
            return GateStatusPending;
        }

        if (isGateOut)
        {
            if (!IsUnreadableIdentifier(expectedContainerNumber)
                && NormalizeIdentifier(detectedContainerNumber) != NormalizeIdentifier(expectedContainerNumber))
            {
                return GateStatusPending;
            }

            if (!IsUnreadableIdentifier(expectedTruckNumber)
                && !IsUnreadableIdentifier(detectedTruckNumber)
                && NormalizeIdentifier(detectedTruckNumber) != NormalizeIdentifier(expectedTruckNumber))
            {
                return GateStatusPending;
            }
        }

        return GateStatusActive;
    }

    public static IReadOnlyList<VisitExceptionDto> BuildExceptions(
        string? containerNumber,
        decimal? containerConfidence,
        string? truckNumber,
        decimal? truckConfidence,
        bool damageFlag,
        bool isGateOut,
        string? gatePassNo,
        string? docsStatus,
        string? expectedContainerNumber = null,
        string? expectedTruckNumber = null,
        string? detectedContainerNumber = null,
        string? detectedTruckNumber = null,
        bool hasDocumentMismatch = false)
    {
        var list = new List<VisitExceptionDto>();

        var normalizedContainer = NormalizeIdentifier(containerNumber);
        var normalizedDetectedContainer = NormalizeIdentifier(detectedContainerNumber);
        var normalizedExpectedContainer = NormalizeIdentifier(expectedContainerNumber);

        var containerUnreadable = IsUnreadableIdentifier(containerNumber);
        var truckExplicitlyUnread = !string.IsNullOrWhiteSpace(truckNumber)
            && (string.Equals(truckNumber.Trim(), "UNKNOWN", StringComparison.OrdinalIgnoreCase)
                || string.Equals(truckNumber.Trim(), "UNREAD", StringComparison.OrdinalIgnoreCase));

        var ocrContainerDiffersFromVisit = !string.IsNullOrEmpty(normalizedDetectedContainer)
            && !string.IsNullOrEmpty(normalizedContainer)
            && normalizedDetectedContainer != normalizedContainer
            && !isGateOut;

        if (containerUnreadable || truckExplicitlyUnread || ocrContainerDiffersFromVisit)
        {
            var detail = containerUnreadable
                ? "Container OCR could not be read"
                : truckExplicitlyUnread
                    ? "Truck OCR could not be read"
                    : $"OCR read {detectedContainerNumber} differs from visit container {containerNumber}";
            list.Add(new VisitExceptionDto(ExceptionUnmatchedOcr, detail, SeverityReview));
        }

        var containerRatio = NormalizeConfidenceRatio(containerConfidence);
        var truckRatio = NormalizeConfidenceRatio(truckConfidence);
        var lowContainer = containerRatio.HasValue && containerRatio.Value < LowConfidenceThresholdRatio;
        var lowTruck = truckRatio.HasValue && IsLowTruckConfidence(truckNumber, truckRatio.Value);

        if (lowContainer || lowTruck)
        {
            var pct = lowContainer
                ? Math.Round(containerRatio!.Value * 100m, 0)
                : Math.Round(truckRatio!.Value * 100m, 0);
            var target = lowContainer ? "Container" : "Truck";
            list.Add(new VisitExceptionDto(ExceptionLowConfidence, $"{target} OCR confidence {pct}% is below 90%", SeverityReview));
        }

        if (damageFlag)
        {
            list.Add(new VisitExceptionDto(ExceptionDamaged, "Damage flagged at gate", SeverityReview));
        }

        if (!isGateOut && string.IsNullOrWhiteSpace(gatePassNo))
        {
            list.Add(new VisitExceptionDto(ExceptionNoGatePass, "No gate pass linked to gate-in visit", SeverityReview));
        }

        if (isGateOut)
        {
            var normalizedTruck = NormalizeIdentifier(truckNumber);
            var normalizedExpectedTruck = NormalizeIdentifier(expectedTruckNumber);

            var wrongContainer = !string.IsNullOrEmpty(normalizedExpectedContainer)
                && !string.IsNullOrEmpty(normalizedContainer)
                && normalizedExpectedContainer != normalizedContainer;

            var wrongTruck = !string.IsNullOrEmpty(normalizedExpectedTruck)
                && !string.IsNullOrEmpty(normalizedTruck)
                && normalizedExpectedTruck != normalizedTruck;

            if (wrongContainer || wrongTruck)
            {
                var detail = wrongContainer
                    ? $"Gate-out container {containerNumber} differs from expected {expectedContainerNumber}"
                    : $"Gate-out truck {truckNumber} differs from expected {expectedTruckNumber}";
                list.Add(new VisitExceptionDto(ExceptionWrongContainer, detail, SeverityStop));
            }

            if (hasDocumentMismatch || IsOutboundDocumentMismatch(gatePassNo, docsStatus))
            {
                var detail = string.IsNullOrWhiteSpace(gatePassNo)
                    ? "Outbound gate pass is missing"
                    : $"Outbound documents status is {docsStatus ?? "Pending"}";
                list.Add(new VisitExceptionDto(ExceptionDocumentMismatch, detail, SeverityStop));
            }
        }

        return list;
    }

    public static bool IsOutboundDocumentMismatch(string? gatePassNo, string? docsStatus)
    {
        if (string.IsNullOrWhiteSpace(gatePassNo))
            return true;

        if (string.IsNullOrWhiteSpace(docsStatus))
            return false;

        return !string.Equals(docsStatus, "Approved", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsLowTruckConfidence(string? truckNumber, decimal truckRatio)
    {
        if (truckRatio >= LowConfidenceThresholdRatio)
            return false;

        // Treat explicit plate reads or non-zero partial reads below 90% as low confidence;
        // ignore missing placeholder plates ("NA"/"N/A") with 0 confidence.
        if (truckRatio > 0m)
            return true;

        return !IsUnreadableIdentifier(truckNumber);
    }
}
