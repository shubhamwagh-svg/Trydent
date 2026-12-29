namespace CFS.Integration.Domain.Entities;

public sealed class GatePassRecord
{
    private GatePassRecord() { }

    public Guid Id { get; private set; }
    public Guid PartnerId { get; private set; }
    public string GatePassNumber { get; private set; } = string.Empty;
    public string ContainerNumber { get; private set; } = string.Empty;
    public string ContainerSize { get; private set; } = string.Empty;
    public string CargoStatus { get; private set; } = string.Empty;
    public string CycleType { get; private set; } = string.Empty;
    public string GateType { get; private set; } = string.Empty;
    public string GatePassStatus { get; private set; } = string.Empty;
    public string? ContainerType { get; private set; }
    public string? MovementCategory { get; private set; }
    public string? SpecialHandling { get; private set; }
    public DateTimeOffset ReceivedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public static GatePassRecord Create(
        Guid partnerId, string gatePassNumber, string containerNumber, string containerSize,
        string cargoStatus, string cycleType, string gateType, string gatePassStatus, DateTimeOffset now,
        string? containerType = null, string? movementCategory = null, string? specialHandling = null)
        => new()
        {
            Id = Guid.NewGuid(),
            PartnerId = partnerId,
            GatePassNumber = gatePassNumber.Trim(),
            ContainerNumber = containerNumber.Trim().ToUpperInvariant(),
            ContainerSize = containerSize.Trim(),
            CargoStatus = cargoStatus.Trim().ToUpperInvariant(),
            CycleType = cycleType.Trim().ToUpperInvariant(),
            GateType = gateType.Trim().ToUpperInvariant(),
            GatePassStatus = gatePassStatus.Trim().ToUpperInvariant(),
            ContainerType = containerType?.Trim().ToUpperInvariant(),
            MovementCategory = movementCategory?.Trim().ToUpperInvariant(),
            SpecialHandling = specialHandling?.Trim().ToUpperInvariant(),
            ReceivedAt = now,
            UpdatedAt = now
        };

    public void Apply(
        string containerNumber, string containerSize, string cargoStatus,
        string cycleType, string gateType, string gatePassStatus, DateTimeOffset now,
        string? containerType = null, string? movementCategory = null, string? specialHandling = null)
    {
        ContainerNumber = containerNumber.Trim().ToUpperInvariant();
        ContainerSize = containerSize.Trim();
        CargoStatus = cargoStatus.Trim().ToUpperInvariant();
        CycleType = cycleType.Trim().ToUpperInvariant();
        GateType = gateType.Trim().ToUpperInvariant();
        GatePassStatus = gatePassStatus.Trim().ToUpperInvariant();
        ContainerType = containerType?.Trim().ToUpperInvariant();
        MovementCategory = movementCategory?.Trim().ToUpperInvariant();
        SpecialHandling = specialHandling?.Trim().ToUpperInvariant();
        UpdatedAt = now;
    }
}
