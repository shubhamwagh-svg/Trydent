using CFS.Gate.Domain.Enums;
using CFS.Gate.Domain.Exceptions;

namespace CFS.Gate.Domain.Entities;

public sealed class Visit
{
    private Visit() { }

    public Guid Id { get; private set; }
    public Guid ClientId { get; private set; }
    public Guid SiteId { get; private set; }
    public string VisitNumber { get; private set; } = null!;
    public string ContainerNumber { get; private set; } = null!;
    public decimal? ContainerNumberConfidence { get; private set; }
    public string? ContainerSize { get; private set; }
    public string TruckNumber { get; private set; } = null!;
    public decimal? TruckNumberConfidence { get; private set; }
    public string? DriverName { get; private set; }
    public string? DriverExternalId { get; private set; }
    public DateTimeOffset? ArrivedAt { get; private set; }
    public DateTimeOffset? DepartedAt { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public string Source { get; private set; } = "OCR";
    public string? BookingNo { get; private set; }
    public string? DocsStatus { get; private set; } = "Pending";
    public string? TaskId { get; private set; }
    public string? GatePassNo { get; private set; }
    public string? ReviewStatus { get; private set; }
    public string GateStatus { get; private set; } = "Active";
    public string? ReviewNotes { get; private set; }
    public Guid? ReviewedByUserId { get; private set; }
    public string? ReviewedByUserName { get; private set; }
    public DateTimeOffset? ReviewedAt { get; private set; }
    public string? SealNo { get; private set; }
    public string? Notes { get; private set; }
    public string? DriverMobile { get; private set; }
    public string? Transporter { get; private set; }
    public Guid? LastEditedByUserId { get; private set; }
    public string? LastEditedByUserName { get; private set; }
    public DateTimeOffset? LastEditedAt { get; private set; }
    public List<VisitContainer> Containers { get; } = [];
    public List<GateEvent> Events { get; } = [];
    public List<VisitAudit> Audits { get; } = [];

    public VisitStatus Status => DepartedAt.HasValue
        ? VisitStatus.Departed
        : ArrivedAt.HasValue
            ? VisitStatus.InYard
            : VisitStatus.AwaitingArrival;

    public static Visit Create(
        Guid clientId,
        Guid siteId,
        string visitNumber,
        string containerNumber,
        decimal? containerConfidence,
        string? containerSize,
        string truckNumber,
        decimal? truckConfidence,
        string? driverName,
        string? driverExternalId,
        DateTimeOffset now)
    {
        if (clientId == Guid.Empty) throw new DomainRuleException("Client is required.");
        if (siteId == Guid.Empty) throw new DomainRuleException("Site is required.");
        if (string.IsNullOrWhiteSpace(visitNumber)) throw new DomainRuleException("Visit number is required.");
        if (string.IsNullOrWhiteSpace(containerNumber)) throw new DomainRuleException("Container number is required.");
        if (string.IsNullOrWhiteSpace(truckNumber)) throw new DomainRuleException("Truck number is required.");

        return new Visit
        {
            Id = Guid.NewGuid(),
            ClientId = clientId,
            SiteId = siteId,
            VisitNumber = visitNumber.Trim(),
            ContainerNumber = NormalizeIdentifier(containerNumber),
            ContainerNumberConfidence = containerConfidence,
            ContainerSize = NormalizeOptional(containerSize),
            TruckNumber = NormalizeIdentifier(truckNumber),
            TruckNumberConfidence = truckConfidence,
            DriverName = NormalizeOptional(driverName),
            DriverExternalId = NormalizeOptional(driverExternalId),
            CreatedAt = now,
            UpdatedAt = now
        };
    }


    public void SetSource(string source) => Source = string.IsNullOrWhiteSpace(source) ? "OCR" : source.Trim().ToUpperInvariant();
    public void SetBookingNo(string? bookingNo) => BookingNo = bookingNo?.Trim();
    public void SetDocsStatus(string? status) => DocsStatus = string.IsNullOrWhiteSpace(status) ? "Pending" : status.Trim();
    public void SetTaskId(string? taskId) => TaskId = taskId?.Trim();
    public void SetGatePassNo(string? gatePassNo) => GatePassNo = gatePassNo?.Trim();
    public void SetSealNo(string? sealNo) => SealNo = sealNo?.Trim();
    public void SetNotes(string? notes) => Notes = notes?.Trim();
    public void SetDriverMobile(string? mobile) => DriverMobile = NormalizeOptional(mobile);
    public void SetTransporter(string? transporter) => Transporter = NormalizeOptional(transporter);

    public void SetGateStatus(string status, Guid? userId = null, string? userName = null, DateTimeOffset? now = null)
    {
        var normalized = NormalizeGateStatus(status);
        GateStatus = normalized;

        if (normalized == "Reviewed")
        {
            ReviewStatus = "Approved";
        }
        else if (normalized == "Pending" && string.Equals(ReviewStatus, "Approved", StringComparison.OrdinalIgnoreCase))
        {
            ReviewStatus = "Pending";
        }

        if (userId.HasValue && userId.Value != Guid.Empty)
        {
            ReviewedByUserId = userId.Value;
            if (!string.IsNullOrWhiteSpace(userName))
            {
                ReviewedByUserName = userName.Trim();
            }
            if (now.HasValue)
            {
                ReviewedAt = now.Value;
            }
        }
        else if (!string.IsNullOrWhiteSpace(userName))
        {
            ReviewedByUserName = userName.Trim();
        }

        if (now.HasValue)
        {
            UpdatedAt = now.Value;
        }
    }

    public static bool TryNormalizeGateStatus(string? status, out string normalized)
    {
        var trimmed = status?.Trim();
        if (string.Equals(trimmed, "Active", StringComparison.OrdinalIgnoreCase))
        {
            normalized = "Active";
            return true;
        }

        if (string.Equals(trimmed, "Pending", StringComparison.OrdinalIgnoreCase))
        {
            normalized = "Pending";
            return true;
        }

        if (string.Equals(trimmed, "Reviewed", StringComparison.OrdinalIgnoreCase))
        {
            normalized = "Reviewed";
            return true;
        }

        if (string.Equals(trimmed, "Manual", StringComparison.OrdinalIgnoreCase))
        {
            normalized = "Manual";
            return true;
        }

        normalized = string.Empty;
        return false;
    }

    public static string NormalizeGateStatus(string? status)
    {
        if (TryNormalizeGateStatus(status, out var normalized))
        {
            return normalized;
        }

        throw new DomainRuleException($"Invalid GateStatus '{status}'. Allowed values are Active, Pending, Reviewed, or Manual.");
    }

    public static string[] ParseGateStatuses(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return [];
        }

        var parts = raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var list = new List<string>(parts.Length);
        foreach (var part in parts)
        {
            list.Add(NormalizeGateStatus(part));
        }

        return list.Distinct(StringComparer.Ordinal).ToArray();
    }

    public void Approve(Guid userId, string? notes, DateTimeOffset now) =>
        Approve(userId, null, notes, now);

    public void Approve(Guid userId, string? userName, string? notes, DateTimeOffset now)
    {
        ReviewStatus = "Approved";
        GateStatus = "Reviewed";
        ReviewNotes = notes?.Trim();
        ReviewedByUserId = userId;
        if (!string.IsNullOrWhiteSpace(userName))
        {
            ReviewedByUserName = userName.Trim();
        }
        ReviewedAt = now;
        UpdatedAt = now;
    }

    public void Reject(Guid userId, string reason, DateTimeOffset now) =>
        Reject(userId, null, reason, now);

    public void Reject(Guid userId, string? userName, string reason, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw new DomainRuleException("Rejection reason is required.");
        ReviewStatus = "Rejected";
        GateStatus = "Pending";
        ReviewNotes = reason.Trim();
        ReviewedByUserId = userId;
        if (!string.IsNullOrWhiteSpace(userName))
        {
            ReviewedByUserName = userName.Trim();
        }
        ReviewedAt = now;
        UpdatedAt = now;
    }

    public void FlagForInspection(Guid userId, string? notes, DateTimeOffset now) =>
        FlagForInspection(userId, null, notes, now);

    public void FlagForInspection(Guid userId, string? userName, string? notes, DateTimeOffset now)
    {
        ReviewStatus = "Flagged";
        GateStatus = "Pending";
        ReviewNotes = notes?.Trim();
        ReviewedByUserId = userId;
        if (!string.IsNullOrWhiteSpace(userName))
        {
            ReviewedByUserName = userName.Trim();
        }
        ReviewedAt = now;
        UpdatedAt = now;
    }

    public void ApplyCorrection(
        string? containerNumber,
        string? size,
        string? truckNumber,
        string? sealNo,
        string? notes,
        DateTimeOffset now) =>
        ApplyCorrection(containerNumber, size, truckNumber, sealNo, notes, null, null, now);

    public void ApplyCorrection(
        string? containerNumber,
        string? size,
        string? truckNumber,
        string? sealNo,
        string? notes,
        Guid? userId,
        string? userName,
        DateTimeOffset now)
    {
        if (!string.IsNullOrWhiteSpace(containerNumber))
        {
            var oldNo = ContainerNumber;
            ContainerNumber = NormalizeIdentifier(containerNumber);
            var container = Containers.FirstOrDefault(c => c.ContainerNumber == oldNo);
            if (container is not null)
            {
                container.UpdateContainerNumber(containerNumber);
            }
        }

        if (!string.IsNullOrWhiteSpace(size))
        {
            ContainerSize = NormalizeOptional(size);
        }

        if (!string.IsNullOrWhiteSpace(truckNumber))
        {
            TruckNumber = NormalizeIdentifier(truckNumber);
        }

        if (sealNo is not null)
        {
            SealNo = sealNo.Trim();
        }

        if (notes is not null)
        {
            Notes = notes.Trim();
        }

        var primary = Containers.FirstOrDefault();
        if (primary is not null)
        {
            primary.SyncFromVisit(ContainerNumber, ContainerSize, SealNo, Notes);
        }

        if (userId.HasValue && userId.Value != Guid.Empty)
        {
            LastEditedByUserId = userId.Value;
            LastEditedByUserName = string.IsNullOrWhiteSpace(userName) ? "System User" : userName.Trim();
            LastEditedAt = now;
        }

        UpdatedAt = now;
    }

    public void CorrectContainerNumber(string originalNumber, string correctedNumber, DateTimeOffset now)
    {
        var normalizedOriginal = NormalizeIdentifier(originalNumber);
        var normalizedCorrected = NormalizeIdentifier(correctedNumber);

        var container = Containers.FirstOrDefault(x => string.Equals(x.ContainerNumber, normalizedOriginal, StringComparison.OrdinalIgnoreCase));
        if (container is not null)
        {
            container.UpdateContainerNumber(correctedNumber);
        }

        if (string.Equals(NormalizeIdentifier(ContainerNumber), normalizedOriginal, StringComparison.OrdinalIgnoreCase))
        {
            ContainerNumber = normalizedCorrected;
        }

        UpdatedAt = now;
    }

    public void UpdateContainerDetails(
        string originalNumber,
        string? correctedNumber,
        decimal? confidence,
        string? size,
        DateTimeOffset now)
    {
        var normalizedOriginal = NormalizeIdentifier(originalNumber);

        var container = Containers.FirstOrDefault(x => string.Equals(x.ContainerNumber, normalizedOriginal, StringComparison.OrdinalIgnoreCase));
        if (container is not null)
        {
            container.UpdateDetails(correctedNumber, confidence, size);
        }

        if (string.Equals(NormalizeIdentifier(ContainerNumber), normalizedOriginal, StringComparison.OrdinalIgnoreCase) ||
            (Containers.Count > 0 && container == Containers[0]))
        {
            if (!string.IsNullOrWhiteSpace(correctedNumber))
            {
                ContainerNumber = NormalizeIdentifier(correctedNumber);
            }

            if (confidence.HasValue)
            {
                ContainerNumberConfidence = confidence.Value;
            }

            if (!string.IsNullOrWhiteSpace(size))
            {
                ContainerSize = NormalizeOptional(size);
            }
        }

        UpdatedAt = now;
    }

    public VisitContainer AddContainer(
        string containerNumber,
        decimal? containerNumberConfidence,
        string? containerSize,
        string? position,
        DateTimeOffset now)
    {
        var normalizedNumber = NormalizeIdentifier(containerNumber);
        var existing = Containers.FirstOrDefault(x => x.ContainerNumber == normalizedNumber);
        if (existing is not null)
            return existing;

        var container = VisitContainer.Create(
            this,
            containerNumber,
            containerNumberConfidence,
            containerSize,
            position,
            now);

        Containers.Add(container);
        return container;
    }

    public VisitContainer AddContainer(
        string containerNumber,
        decimal? containerNumberConfidence,
        string? containerSize,
        string? position,
        DateTimeOffset now,
        string? location,
        bool damageFlag,
        string? gateType,
        string? containerType,
        string? importType,
        string? igmNumber,
        string? itemNumber,
        bool hazardous,
        bool onHold,
        bool buffer,
        string? machine,
        string? trailerNumber,
        string? sealNo = null,
        string? notes = null)
    {
        var container = AddContainer(containerNumber, containerNumberConfidence, containerSize, position, now);
        container.SetManualDetails(
            location,
            damageFlag,
            gateType,
            containerType,
            importType,
            igmNumber,
            itemNumber,
            hazardous,
            onHold,
            buffer,
            machine,
            trailerNumber,
            sealNo,
            notes);
        return container;
    }

    public GateEvent AddEvent(
        GateEventType eventType,
        string sourceEventId,
        string deviceId,
        DateTimeOffset capturedAt,
        Guid? createdByUserId,
        string detectedContainerNumber,
        decimal? detectedContainerConfidence,
        string? detectedContainerSize,
        string detectedTruckNumber,
        decimal? detectedTruckConfidence,
        DateTimeOffset receivedAt,
        string? gateStatus = null)
    {
        if (eventType == GateEventType.GateIn)
        {
            ArrivedAt = capturedAt;
            if (DepartedAt.HasValue && DepartedAt.Value < ArrivedAt.Value)
            {
                DepartedAt = ArrivedAt.Value;
            }
        }
        else
        {
            // For GATE_OUT: If ArrivedAt is not yet set (standalone exit or container already in yard),
            // initialize ArrivedAt to capturedAt so that arrived_at is never null when departed_at is set,
            // satisfying PostgreSQL: ck_departure CHECK(departed_at IS NULL OR (arrived_at IS NOT NULL AND departed_at >= arrived_at))
            if (ArrivedAt is null)
            {
                ArrivedAt = capturedAt;
            }
            DepartedAt = capturedAt < ArrivedAt.Value ? ArrivedAt.Value : capturedAt;
        }

        UpdatedAt = receivedAt;

        var gateEvent = GateEvent.Create(
            Id,
            ClientId,
            SiteId,
            eventType,
            sourceEventId,
            deviceId,
            capturedAt,
            receivedAt,
            createdByUserId,
            NormalizeIdentifier(detectedContainerNumber),
            detectedContainerConfidence,
            NormalizeOptional(detectedContainerSize),
            NormalizeIdentifier(detectedTruckNumber),
            detectedTruckConfidence,
            string.IsNullOrWhiteSpace(gateStatus) ? null : NormalizeGateStatus(gateStatus));

        Events.Add(gateEvent);
        return gateEvent;
    }

    private static string NormalizeIdentifier(string value) =>
        new(value.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string ToApiValue(GateEventType value) =>
        value == GateEventType.GateIn ? "GATE_IN" : "GATE_OUT";
}
