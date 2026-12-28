namespace CFS.Gate.Application.Inventory.Models;

public sealed record YardSlotDto(
    string? Block,
    string? Row,
    string? Bay,
    string? Tier);

public sealed record InventoryContainerDto(
    string Id,
    string ContainerNo,
    string SizeType,
    string? IsoCode,
    string Line,
    string FullEmpty,
    string CargoType,
    string Status,
    string CurrentLocation,
    YardSlotDto? YardSlot,
    string YardStatus,
    string LastAction,
    DateTimeOffset? GateInAt,
    DateTimeOffset? GateOutAt,
    int DaysInYard,
    int ActiveHolds,
    string Condition,
    bool DamageFlag,
    string? ConditionNote,
    string? SealNo,
    int? TareWeightKg,
    int? GrossWeightKg,
    string? CustomerName,
    string? Cha,
    string? BookingNo,
    string? BoeNo,
    string? CargoDescription,
    bool Hazardous,
    bool Reefer,
    bool HasBoe,
    bool IsStarred,
    DateTimeOffset? LastUpdatedAt,
    string? TaskId = "-",
    string? TaskStatus = "-",
    string? TaskDestination = "-",
    string? ContainerType = "-",
    string? MovementCategory = "-",
    string? SpecialHandling = "-",
    int? ActiveHoldCount = null,
    IReadOnlyList<string>? ActiveHoldTypes = null,
    string Holds = "None",
    [property: System.Text.Json.Serialization.JsonIgnore] string? TruckNumber = null,
    string? Zone = null,
    double? ReeferTemperatureC = null,
    bool? PowerConnected = null,
    int? MaxGrossKg = null,
    int? PayloadKg = null,
    string? ManufactureDate = null,
    bool IsHighRisk = false,
    string? HighRiskCategory = null)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public int ResolvedActiveHoldCount => ActiveHoldCount ?? ActiveHolds;
}

public sealed record InventoryContainerDetailDto(
    string Id,
    string ContainerNo,
    string SizeType,
    string? IsoCode,
    string Line,
    string FullEmpty,
    string CargoType,
    string Status,
    string CurrentLocation,
    YardSlotDto? YardSlot,
    string YardStatus,
    string LastAction,
    DateTimeOffset? GateInAt,
    DateTimeOffset? GateOutAt,
    int DaysInYard,
    int ActiveHolds,
    string Condition,
    bool DamageFlag,
    string? ConditionNote,
    string? SealNo,
    int? TareWeightKg,
    int? GrossWeightKg,
    string? CustomerName,
    string? Cha,
    string? BookingNo,
    string? BoeNo,
    string? CargoDescription,
    bool Hazardous,
    bool Reefer,
    bool HasBoe,
    bool IsStarred,
    DateTimeOffset? LastUpdatedAt,
    int? MaxGrossKg,
    int? PayloadKg,
    string? ManufactureDate,
    string? Zone,
    double? TemperatureC,
    bool? PowerConnected,
    string? GateLocation,
    DateTimeOffset? LastMoveAt,
    IReadOnlyList<string> VisitIds,
    string? TaskId = "-",
    string? TaskStatus = "-",
    string? TaskDestination = "-",
    string? ContainerType = "-",
    string? MovementCategory = "-",
    string? SpecialHandling = "-",
    int? ActiveHoldCount = null,
    IReadOnlyList<string>? ActiveHoldTypes = null,
    string Holds = "None",
    [property: System.Text.Json.Serialization.JsonIgnore] string? TruckNumber = null,
    double? ReeferTemperatureC = null,
    bool IsHighRisk = false,
    string? HighRiskCategory = null);

public sealed record ContainerMovementStageDto(
    int Seq,
    string Stage,
    bool Done,
    DateTimeOffset? At = null,
    string? Location = null,
    string? TruckNo = null,
    string? DriverName = null,
    string? DeviceId = null,
    decimal? OcrConfidence = null,
    string? IsoCode = null,
    int? DwellDays = null,
    string? Slot = null,
    string? Operator = null,
    string? Equipment = null,
    string? FromSlot = null,
    string? ToSlot = null,
    string? JobId = null);

public sealed record ContainerMoveResultDto(
    string JobId,
    string? FromSlot,
    string ToSlot,
    DateTimeOffset At);

public sealed record HoldContainerSummaryDto(
    string SizeType,
    string ShippingLine,
    string Location,
    string? CargoDescription);

public sealed record ContainerHoldDto(
    [property: System.Text.Json.Serialization.JsonPropertyName("id")] string Id,
    string Ref,
    string Type,
    string Reason,
    string? Remarks,
    string Status,
    string CreatedBy,
    DateTimeOffset CreatedAt,
    string? ReleasedBy,
    DateTimeOffset? ReleasedAt,
    string ContainerNo = "",
    string? Material = null,
    string? Notes = null,
    Guid? CreatedByUserId = null,
    Guid? ReleasedByUserId = null,
    string? ReleaseNote = null,
    HoldContainerSummaryDto? Container = null)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public string HoldId => Id;
}

public sealed record HoldTypeCountDto(
    string Type,
    int Count);

public sealed record HoldsSummaryDto(
    int OnHold,
    int HeldOver48h,
    int HeldToday,
    int ReleasedToday,
    IReadOnlyList<HoldTypeCountDto> ByType);

public sealed record HoldsSearchCriteria(
    string? Status = null,
    string? Search = null,
    string? Type = null,
    DateTimeOffset? From = null,
    DateTimeOffset? To = null,
    int Page = 1,
    int PageSize = 25,
    string? Sort = null);

public sealed record ContainerDocumentDto(
    string DocumentId,
    string Type,
    string FileName,
    DateTimeOffset UploadedAt,
    string UploadedBy,
    long SizeBytes);

public sealed record DocumentFileResultDto(
    string FileName,
    string ContentType,
    byte[] Data);

public sealed record ContainerCustomsDto(
    string? CustomsStatus,
    string? Cha,
    string? BillOfEntry,
    DateTimeOffset? Examination,
    string? DutyPayment);

public sealed record UpsertCustomsRequestDto(
    string? CustomsStatus,
    string? Cha,
    string? BillOfEntry,
    DateTimeOffset? Examination,
    string? DutyPayment);

public sealed record InventoryContainerEventDto(
    string Event,
    DateTimeOffset EventAt,
    string Id,
    string ContainerNo,
    string SizeType,
    string? IsoCode,
    string Line,
    string FullEmpty,
    string CargoType,
    string Status,
    string CurrentLocation,
    YardSlotDto? YardSlot,
    string YardStatus,
    string LastAction,
    DateTimeOffset? GateInAt,
    DateTimeOffset? GateOutAt,
    int DaysInYard,
    int ActiveHolds,
    bool DamageFlag,
    string? SealNo,
    string? CustomerName,
    string? Cha,
    string? BookingNo,
    string? BoeNo,
    bool Hazardous,
    bool Reefer,
    bool IsStarred,
    DateTimeOffset? LastUpdatedAt,
    string? TaskId = "-",
    string? TaskStatus = "-",
    string? TaskDestination = "-",
    string? ContainerType = "-",
    string? MovementCategory = "-",
    string? SpecialHandling = "-",
    int? ActiveHoldCount = null,
    IReadOnlyList<string>? ActiveHoldTypes = null,
    string Holds = "None",
    string? Zone = null,
    double? ReeferTemperatureC = null,
    bool? PowerConnected = null,
    int? MaxGrossKg = null,
    int? PayloadKg = null,
    string? ManufactureDate = null);

public sealed record ContainerPhotoDto(
    string PhotoId,
    string Group,
    string ImageType,
    string CameraId,
    DateTimeOffset CapturedAt,
    string Url,
    string ThumbnailUrl);

public sealed record ContainerAlertDto(
    string AlertId,
    DateTimeOffset At,
    string Level,
    string Type,
    string Text,
    string Status);

public sealed record ContainerAuditDto(
    DateTimeOffset At,
    string Actor,
    string Action,
    string Text,
    string? PreviousContainerNo = null,
    string? Reason = null);

public sealed record ContainerHistoryStepDto(
    int Seq,
    string Kind,
    DateTimeOffset At,
    string Title,
    string? Badge,
    string From,
    string To,
    string Path,
    string By);

public sealed record ContainerHistoryOtherChangeDto(
    DateTimeOffset At,
    string Action,
    string Text,
    string? Reason,
    string By);

public sealed record ContainerHistoryReportItemDto(
    string ContainerNo,
    bool Departed,
    string LastLocation,
    string LastEvent,
    DateTimeOffset LastAt,
    int Moves,
    IReadOnlyList<ContainerHistoryStepDto> Steps,
    IReadOnlyList<ContainerHistoryOtherChangeDto> OtherChanges);

public sealed record DwellTierDto(
    string Label,
    int Min,
    int? Max,
    int Count,
    int PreviousCount);

public sealed record DwellSummaryDto(
    DateTimeOffset At,
    int InYard,
    double AvgDwellDays,
    IReadOnlyList<DwellTierDto> Tiers,
    int PreviousInYard);

public sealed record DwellAgingItemDto(
    string ContainerNo,
    int DaysInYard,
    YardSlotDto? YardSlot,
    string Status,
    string? HoldType);

public sealed record DwellHeatmapItemDto(
    string Block,
    IReadOnlyList<int> Tiers);

public sealed record SavedFilterDto(
    string Id,
    string Name,
    bool IsDefault,
    string? Search,
    object? Quick,
    object? Advanced);

public sealed record InventoryHazardousByCargoDto(
    [property: System.Text.Json.Serialization.JsonPropertyName("import")] int Import,
    [property: System.Text.Json.Serialization.JsonPropertyName("export")] int Export,
    [property: System.Text.Json.Serialization.JsonPropertyName("empty")] int Empty);

public sealed record InventoryByCargoDto(
    int Import,
    int Export,
    int Empty,
    int Hazardous,
    InventoryHazardousByCargoDto? HazardousBreakdown = null);

public sealed record InventoryByLineItemDto(
    string Line,
    int Total,
    int Size20,
    int Size40,
    int Size45);

public sealed record InventoryByLineSummaryDto(
    int Total,
    IReadOnlyList<InventoryByLineItemDto> Items);

public sealed record InventoryCargoItemDto(
    string Cargo,
    int Count,
    double Percentage);

public sealed record InventoryCargoBreakdownDto(
    int Import,
    int Export,
    int Empty,
    int Hazardous,
    int Total,
    IReadOnlyList<InventoryCargoItemDto> Items);

public sealed record TypeCountPercentageDto(
    int Count,
    double Percentage);

public sealed record InventoryTypeItemDto(
    string Type,
    int Count,
    double Percentage);

public sealed record InventoryTypeBreakdownDto(
    int Total,
    TypeCountPercentageDto Reefer,
    TypeCountPercentageDto Dry,
    TypeCountPercentageDto OpenTop,
    TypeCountPercentageDto Flatbed,
    TypeCountPercentageDto SideDump,
    TypeCountPercentageDto Curtainside,
    TypeCountPercentageDto Livestock,
    TypeCountPercentageDto Tanker,
    TypeCountPercentageDto Hopper,
    IReadOnlyList<InventoryTypeItemDto> Items)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public TypeCountPercentageDto Hoppe => Hopper;
}

public sealed record InventoryTypeCargoCountsResponse(
    Guid ClientId,
    Guid SiteId,
    int TotalContainers,
    InventoryCargoBreakdownDto ByCargo,
    InventoryTypeBreakdownDto ByType);

public sealed record InventoryOverstayDto(
    int Count,
    int ThresholdDays);

public sealed record InventoryChangeInRangeDto(
    int Total,
    int Import,
    int Export,
    int Empty,
    int Overstay);

public sealed record InventorySummaryDto(
    int Total,
    InventoryByCargoDto ByCargo,
    InventoryOverstayDto Overstay,
    int GateIn,
    int GateOut,
    InventoryChangeInRangeDto ChangeInRange,
    IReadOnlyList<InventoryByLineItemDto>? ByLine = null);

public sealed record YardAvgDwellDto(
    [property: System.Text.Json.Serialization.JsonPropertyName("value")] double Value,
    [property: System.Text.Json.Serialization.JsonPropertyName("unit")] string Unit = "days");

public sealed record YardSummaryByCargoDto(
    [property: System.Text.Json.Serialization.JsonPropertyName("import")] int Import,
    [property: System.Text.Json.Serialization.JsonPropertyName("export")] int Export,
    [property: System.Text.Json.Serialization.JsonPropertyName("empty")] int Empty,
    [property: System.Text.Json.Serialization.JsonPropertyName("hazardousBreakdown")] InventoryHazardousByCargoDto HazardousBreakdown);

public sealed record YardSummaryDto(
    [property: System.Text.Json.Serialization.JsonPropertyName("at")] string At,
    [property: System.Text.Json.Serialization.JsonPropertyName("inYard")] int InYard,
    [property: System.Text.Json.Serialization.JsonPropertyName("avgDwell")] YardAvgDwellDto AvgDwell,
    [property: System.Text.Json.Serialization.JsonPropertyName("byCargo")] YardSummaryByCargoDto ByCargo);

public sealed record InventoryLookupsDto(
    IReadOnlyList<string> ShippingLines,
    IReadOnlyList<string> YardBlocks,
    IReadOnlyList<string> Sizes,
    IReadOnlyList<string> Types,
    IReadOnlyList<string> HoldTypes,
    IReadOnlyList<string> DocumentTypes);

public sealed record InventorySearchCriteria(
    int Page = 1,
    int PageSize = 25,
    string? Search = null,
    string? Status = null,
    string? Size = null,
    string? Type = null,
    string? Line = null,
    string? Block = null,
    string? Hold = null,
    string? Location = null,
    DateTimeOffset? GateInFrom = null,
    DateTimeOffset? GateInTo = null,
    DateTimeOffset? GateOutFrom = null,
    DateTimeOffset? GateOutTo = null,
    int? DwellMin = null,
    int? DwellMax = null,
    string? Customer = null,
    string? Boe = null,
    string? Booking = null,
    string? Truck = null,
    string? Hazardous = null,
    string? Reefer = null,
    string? Sort = null,
    string? ContainerNo = null,
    string? ByCargo = null,
    string? Dwell = null,
    DateOnly? Date = null,
    bool? IncludeNullYardLocation = null,
    IReadOnlyList<string>? YardStatuses = null,
    bool? HighRisk = null);

public sealed record MoveContainerRequestDto(
    string Block,
    string Row,
    string Bay,
    string Tier,
    string? Reason);

public sealed record CreateHoldRequestDto(
    string Type,
    string Reason,
    string? Remarks,
    string? Ref = null,
    string? Material = null,
    string? Notes = null);

public sealed record ReleaseHoldRequestDto(
    string? Note = null,
    string? Remarks = null);

public sealed record AddContainerRequestDto(
    string ContainerNo,
    string SizeType,
    string Line,
    string FullEmpty,
    YardSlotDto? YardSlot,
    string? YardStatus,
    string? CustomerName,
    string? BookingNo,
    int? GrossWeightKg,
    string? SealNo,
    bool? IsHazardous,
    IReadOnlyList<CreateHoldRequestDto>? Holds,
    string? IsoCode = null);

public sealed record BulkAddContainerItemDto(
    int RowNo,
    string? ContainerNo,
    string? SizeType,
    string? Line,
    string? FullEmpty,
    string? IsoCode = null,
    YardSlotDto? YardSlot = null,
    string? YardStatus = null,
    string? CustomerName = null,
    string? BookingNo = null,
    int? GrossWeightKg = null,
    string? SealNo = null,
    bool? IsHazardous = null);

public sealed record BulkAddContainersRequestDto(
    string? FileName,
    IReadOnlyList<BulkAddContainerItemDto> Items);

public sealed record BulkAddContainerRowResultDto(
    int RowNo,
    string ContainerNo,
    bool Ok,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? Error = null);

public sealed record BulkAddContainersResponseDto(
    int Added,
    int Failed,
    IReadOnlyList<BulkAddContainerRowResultDto> Results);

public sealed record EditContainerRequestDto(
    string ContainerNo,
    string? PreviousContainerNo,
    string? Reason,
    string? IsoCode,
    string SizeType,
    string Line,
    string FullEmpty,
    string? CustomerName,
    string? BookingNo,
    string? SealNo,
    int? GrossWeightKg,
    bool? IsHazardous);

public sealed record CreateSavedFilterRequestDto(
    string Name,
    bool IsDefault,
    string? Search,
    string? QuickJson,
    string? AdvancedJson);

