using CFS.Gate.Domain.Exceptions;

namespace CFS.Gate.Domain.Entities;

public sealed class GatePass
{
    private GatePass() { }

    public Guid Id { get; private set; }
    public Guid ClientId { get; private set; }
    public Guid SiteId { get; private set; }
    public string GatePassNumber { get; private set; } = null!;
    public string ContainerNumber { get; private set; } = null!;
    public string? ContainerSize { get; private set; }
    public string? CargoStatus { get; private set; }
    public string? CycleType { get; private set; }
    public string GateType { get; private set; } = null!;
    public string Status { get; private set; } = null!;
    public string GatePassStatus => Status;
    public string? ContainerType { get; private set; }
    public string? MovementCategory { get; private set; }
    public string? SpecialHandling { get; private set; }
    public Guid? PartnerId { get; private set; }
    public string? PartnerCode { get; private set; }
    public string? Sender { get; private set; }
    public string? Receiver { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public bool? IsDeleted { get; private set; }

    public static GatePass Create(
        Guid clientId,
        Guid siteId,
        string gatePassNumber,
        string containerNumber,
        string? containerSize,
        string? cargoStatus,
        string? cycleType,
        string gateType,
        string status,
        Guid? partnerId,
        string? partnerCode,
        string? sender,
        string? receiver,
        DateTimeOffset now,
        string? containerType = null,
        string? movementCategory = null,
        string? specialHandling = null)
    {
        if (clientId == Guid.Empty) throw new DomainRuleException("Client is required.");
        if (siteId == Guid.Empty) throw new DomainRuleException("Site is required.");
        if (string.IsNullOrWhiteSpace(gatePassNumber)) throw new DomainRuleException("Gate pass number is required.");
        if (string.IsNullOrWhiteSpace(containerNumber)) throw new DomainRuleException("Container number is required.");
        if (string.IsNullOrWhiteSpace(gateType)) throw new DomainRuleException("Gate type is required.");
        if (string.IsNullOrWhiteSpace(status)) throw new DomainRuleException("Status is required.");

        return new GatePass
        {
            Id = Guid.NewGuid(),
            ClientId = clientId,
            SiteId = siteId,
            GatePassNumber = gatePassNumber.Trim().ToUpperInvariant(),
            ContainerNumber = NormalizeIdentifier(containerNumber),
            ContainerSize = containerSize?.Trim(),
            CargoStatus = cargoStatus?.Trim().ToUpperInvariant(),
            CycleType = cycleType?.Trim().ToUpperInvariant(),
            GateType = NormalizeGateType(gateType),
            Status = status.Trim().ToUpperInvariant(),
            PartnerId = partnerId,
            PartnerCode = partnerCode?.Trim() ?? partnerId?.ToString(),
            Sender = sender?.Trim(),
            Receiver = receiver?.Trim(),
            ContainerType = containerType?.Trim().ToUpperInvariant(),
            MovementCategory = movementCategory?.Trim().ToUpperInvariant(),
            SpecialHandling = specialHandling?.Trim().ToUpperInvariant(),
            CreatedAt = now,
            UpdatedAt = now,
            IsDeleted = false
        };
    }

    public static GatePass Create(
        Guid clientId,
        Guid siteId,
        string gatePassNumber,
        string containerNumber,
        string? containerSize,
        string? cargoStatus,
        string? cycleType,
        string gateType,
        string status,
        string? partnerCode,
        string? sender,
        string? receiver,
        DateTimeOffset now) =>
        Create(clientId, siteId, gatePassNumber, containerNumber, containerSize, cargoStatus, cycleType, gateType, status, null, partnerCode, sender, receiver, now);

    public static GatePass Create(
        Guid clientId,
        Guid siteId,
        string gatePassNumber,
        string containerNumber,
        string? containerSize,
        string? cargoStatus,
        string? cycleType,
        string gateType,
        string status,
        string? sender,
        string? receiver,
        DateTimeOffset now) =>
        Create(clientId, siteId, gatePassNumber, containerNumber, containerSize, cargoStatus, cycleType, gateType, status, null, null, sender, receiver, now);

    public void Update(
        string containerNumber,
        string? containerSize,
        string? cargoStatus,
        string? cycleType,
        string gateType,
        string status,
        Guid? partnerId,
        string? partnerCode,
        string? sender,
        string? receiver,
        DateTimeOffset now,
        string? containerType = null,
        string? movementCategory = null,
        string? specialHandling = null)
    {
        if (string.IsNullOrWhiteSpace(containerNumber)) throw new DomainRuleException("Container number is required.");
        if (string.IsNullOrWhiteSpace(gateType)) throw new DomainRuleException("Gate type is required.");
        if (string.IsNullOrWhiteSpace(status)) throw new DomainRuleException("Status is required.");

        ContainerNumber = NormalizeIdentifier(containerNumber);
        ContainerSize = containerSize?.Trim();
        CargoStatus = cargoStatus?.Trim().ToUpperInvariant();
        CycleType = cycleType?.Trim().ToUpperInvariant();
        GateType = NormalizeGateType(gateType);
        Status = status.Trim().ToUpperInvariant();
        if (containerType is not null)
        {
            ContainerType = containerType.Trim().ToUpperInvariant();
        }
        if (movementCategory is not null)
        {
            MovementCategory = movementCategory.Trim().ToUpperInvariant();
        }
        if (specialHandling is not null)
        {
            SpecialHandling = specialHandling.Trim().ToUpperInvariant();
        }
        if (partnerId.HasValue)
        {
            PartnerId = partnerId;
        }
        if (!string.IsNullOrWhiteSpace(partnerCode))
        {
            PartnerCode = partnerCode.Trim();
        }
        else if (partnerId.HasValue && string.IsNullOrWhiteSpace(PartnerCode))
        {
            PartnerCode = partnerId.Value.ToString();
        }
        Sender = sender?.Trim();
        Receiver = receiver?.Trim();
        UpdatedAt = now;
    }

    public void Update(
        string containerNumber,
        string? containerSize,
        string? cargoStatus,
        string? cycleType,
        string gateType,
        string status,
        string? partnerCode,
        string? sender,
        string? receiver,
        DateTimeOffset now) =>
        Update(containerNumber, containerSize, cargoStatus, cycleType, gateType, status, null, partnerCode, sender, receiver, now);

    public void Update(
        string containerNumber,
        string? containerSize,
        string? cargoStatus,
        string? cycleType,
        string gateType,
        string status,
        string? sender,
        string? receiver,
        DateTimeOffset now) =>
        Update(containerNumber, containerSize, cargoStatus, cycleType, gateType, status, null, null, sender, receiver, now);

    public void Cancel(DateTimeOffset now)
    {
        Status = "GATEPASS_CANCELLED";
        UpdatedAt = now;
    }

    public void MarkAsConsumed(DateTimeOffset now)
    {
        IsDeleted = true;
        UpdatedAt = now;
    }

    private static string NormalizeIdentifier(string value) =>
        new(value.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());

    private static string NormalizeGateType(string gateType)
    {
        var upper = gateType.Trim().ToUpperInvariant();
        return upper switch
        {
            "IN" => "GATE_IN",
            "OUT" => "GATE_OUT",
            _ => upper
        };
    }
}
