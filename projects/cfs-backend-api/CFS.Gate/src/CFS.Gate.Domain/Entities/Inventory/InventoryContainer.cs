using CFS.Gate.Domain.Exceptions;

namespace CFS.Gate.Domain.Entities.Inventory;

public sealed class InventoryContainer
{
    private InventoryContainer() { }

    public Guid Id { get; private set; }
    public Guid ClientId { get; private set; }
    public Guid SiteId { get; private set; }
    public string ContainerNo { get; private set; } = null!;
    public string SizeType { get; private set; } = null!;
    public string? IsoCode { get; private set; }
    public string Line { get; private set; } = null!;
    public string FullEmpty { get; private set; } = "Full";
    public string CargoType { get; private set; } = "Import";
    public string Status { get; private set; } = "Import";
    public string CurrentLocation { get; private set; } = "In Yard";
    public string YardStatus { get; private set; } = "In Yard";
    public string? Block { get; private set; }
    public string? Row { get; private set; }
    public string? Bay { get; private set; }
    public string? Tier { get; private set; }
    public string LastAction { get; private set; } = "Gated In";
    public DateTimeOffset? GateInAt { get; private set; }
    public DateTimeOffset? GateOutAt { get; private set; }
    public string Condition { get; private set; } = "Good";
    public bool DamageFlag { get; private set; }
    public string? ConditionNote { get; private set; }
    public string? SealNo { get; private set; }
    public int? TareWeightKg { get; private set; }
    public int? GrossWeightKg { get; private set; }
    public string? CustomerName { get; private set; }
    public string? Cha { get; private set; }
    public string? BookingNo { get; private set; }
    public string? BoeNo { get; private set; }
    public string? CargoDescription { get; private set; }
    public bool Hazardous { get; private set; }
    public bool Reefer { get; private set; }
    public int? MaxGrossKg { get; private set; }
    public int? PayloadKg { get; private set; }
    public string? ManufactureDate { get; private set; }
    public string? Zone { get; private set; }
    public double? TemperatureC { get; private set; }
    public bool PowerConnected { get; private set; }
    public string? GateLocation { get; private set; }
    public DateTimeOffset? LastMoveAt { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public static InventoryContainer Create(
        Guid clientId,
        Guid siteId,
        string containerNo,
        string sizeType,
        string line,
        string fullEmpty,
        string cargoType,
        string yardStatus,
        string? block,
        string? row,
        string? bay,
        string? tier,
        string? customerName,
        string? bookingNo,
        int? grossWeightKg,
        string? sealNo,
        bool hazardous,
        DateTimeOffset now,
        string? isoCode = null,
        DateTimeOffset? gateInAt = null)
    {
        if (clientId == Guid.Empty) throw new DomainRuleException("Client is required.");
        if (siteId == Guid.Empty) throw new DomainRuleException("Site is required.");
        if (string.IsNullOrWhiteSpace(containerNo)) throw new DomainRuleException("Container number is required.");
        if (string.IsNullOrWhiteSpace(sizeType)) throw new DomainRuleException("SizeType is required.");
        if (string.IsNullOrWhiteSpace(line)) throw new DomainRuleException("Line is required.");

        var normalizedContainerNo = NormalizeContainerNo(containerNo);
        var trimmedSizeType = sizeType.Trim();
        var tareKg = EstimateTareWeightKg(trimmedSizeType);
        var resolvedIso = string.IsNullOrWhiteSpace(isoCode) ? DeriveIsoCode(trimmedSizeType) : isoCode.Trim().ToUpperInvariant();
        var isReefer = trimmedSizeType.Contains("Reefer", StringComparison.OrdinalIgnoreCase);

        return new InventoryContainer
        {
            Id = Guid.NewGuid(),
            ClientId = clientId,
            SiteId = siteId,
            ContainerNo = normalizedContainerNo,
            SizeType = trimmedSizeType,
            IsoCode = resolvedIso,
            Line = line.Trim().ToUpperInvariant(),
            FullEmpty = NormalizeFullEmpty(fullEmpty),
            CargoType = NormalizeCargoType(cargoType),
            Status = NormalizeCargoType(cargoType),
            CurrentLocation = "In Yard",
            YardStatus = string.IsNullOrWhiteSpace(yardStatus) ? "In Yard" : yardStatus.Trim(),
            Block = block?.Trim().ToUpperInvariant(),
            Row = row?.Trim().ToUpperInvariant(),
            Bay = bay?.Trim().ToUpperInvariant(),
            Tier = tier?.Trim().ToUpperInvariant(),
            LastAction = "Added Manually",
            GateInAt = gateInAt ?? now,
            GateOutAt = null,
            Condition = "Good",
            DamageFlag = false,
            ConditionNote = null,
            SealNo = sealNo?.Trim(),
            TareWeightKg = tareKg,
            GrossWeightKg = grossWeightKg,
            CustomerName = customerName?.Trim(),
            Cha = null,
            BookingNo = bookingNo?.Trim(),
            BoeNo = null,
            CargoDescription = null,
            Hazardous = hazardous,
            Reefer = isReefer,
            MaxGrossKg = null,
            PayloadKg = null,
            ManufactureDate = null,
            Zone = null,
            TemperatureC = null,
            PowerConnected = false,
            GateLocation = "Manual Entry",
            LastMoveAt = now,
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    public void UpdateDetails(
        string? newContainerNo,
        string? isoCode,
        string sizeType,
        string line,
        string fullEmpty,
        string? customerName,
        string? bookingNo,
        string? sealNo,
        int? grossWeightKg,
        bool hazardous,
        DateTimeOffset now)
    {
        if (!string.IsNullOrWhiteSpace(newContainerNo))
        {
            ContainerNo = NormalizeContainerNo(newContainerNo);
        }

        var trimmedSizeType = sizeType.Trim();
        var tareKg = EstimateTareWeightKg(trimmedSizeType);
        var isReefer = trimmedSizeType.Contains("Reefer", StringComparison.OrdinalIgnoreCase);

        SizeType = trimmedSizeType;
        IsoCode = string.IsNullOrWhiteSpace(isoCode) ? DeriveIsoCode(trimmedSizeType) : isoCode.Trim().ToUpperInvariant();
        Line = line.Trim().ToUpperInvariant();
        FullEmpty = NormalizeFullEmpty(fullEmpty);
        CustomerName = string.IsNullOrWhiteSpace(customerName) ? null : customerName.Trim();
        BookingNo = string.IsNullOrWhiteSpace(bookingNo) ? null : bookingNo.Trim();
        SealNo = string.IsNullOrWhiteSpace(sealNo) ? null : sealNo.Trim();
        TareWeightKg = tareKg;
        GrossWeightKg = grossWeightKg;
        PayloadKg = MaxGrossKg.HasValue && TareWeightKg.HasValue ? Math.Max(0, MaxGrossKg.Value - TareWeightKg.Value) : null;
        Hazardous = hazardous;
        Reefer = isReefer;
        LastAction = !string.IsNullOrWhiteSpace(newContainerNo) ? "Renamed" : "Edited";
        UpdatedAt = now;
    }

    public void Move(string block, string row, string bay, string tier, string reason, DateTimeOffset now)
    {
        Block = block.Trim().ToUpperInvariant();
        Row = row.Trim().ToUpperInvariant();
        Bay = bay.Trim().ToUpperInvariant();
        Tier = tier.Trim().ToUpperInvariant();
        LastAction = "Moved";
        LastMoveAt = now;
        UpdatedAt = now;
    }

    public void UpdateStatus(string newStatus, DateTimeOffset now)
    {
        Status = newStatus;
        UpdatedAt = now;
    }

    public void SetYardStatus(string newYardStatus, DateTimeOffset now)
    {
        YardStatus = newYardStatus;
        UpdatedAt = now;
    }

    public void GateOut(DateTimeOffset outAt)
    {
        GateOutAt = outAt;
        CurrentLocation = "Gate Out";
        YardStatus = "Gate Out";
        Status = "Gate-Out";
        Block = null;
        Row = null;
        Bay = null;
        Tier = null;
        LastAction = "Gated Out";
        UpdatedAt = outAt;
    }

    private static string NormalizeContainerNo(string value) =>
        new(value.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());

    private static string NormalizeFullEmpty(string? value) =>
        string.Equals(value, "Empty", StringComparison.OrdinalIgnoreCase) ? "Empty" : "Full";

    private static string NormalizeCargoType(string? value) =>
        string.Equals(value, "Export", StringComparison.OrdinalIgnoreCase) ? "Export" :
        string.Equals(value, "Empty", StringComparison.OrdinalIgnoreCase) ? "Empty" : "Import";

    private static string? DeriveIsoCode(string sizeType)
    {
        if (sizeType.Contains("20", StringComparison.OrdinalIgnoreCase)) return "22G1";
        if (sizeType.Contains("45", StringComparison.OrdinalIgnoreCase)) return "45G1";
        if (sizeType.Contains("40", StringComparison.OrdinalIgnoreCase))
            return sizeType.Contains("HC", StringComparison.OrdinalIgnoreCase) ? "45G1" : "42G1";
        return "42G1";
    }

    private static int EstimateTareWeightKg(string sizeType) =>
        sizeType.Contains("20", StringComparison.OrdinalIgnoreCase) ? 2200 : 3800;

    private static string DeriveZone(string cargoType) =>
        cargoType switch
        {
            "Export" => "Export Yard",
            "Empty" => "Empty Depot",
            _ => "Import Yard"
        };
}

