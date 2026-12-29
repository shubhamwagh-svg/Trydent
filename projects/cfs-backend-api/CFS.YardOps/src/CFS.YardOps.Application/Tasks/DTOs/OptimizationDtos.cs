namespace CFS.YardOps.Application.Tasks.DTOs;

public sealed record SlotRecommendationItem(
    string Slot,
    double Score,
    string? Label = null,
    IReadOnlyList<string>? Tags = null,
    string? BlockDetail = null);

public sealed record OptimizationFactorDto(
    string Factor,
    int DefaultWeight,
    double Score,
    double WeightedScore,
    string Note);

public sealed record TaskOptimizationBreakdownDto(
    string Slot,
    double TotalScore,
    string Label,
    string? BlockDetail,
    IReadOnlyList<OptimizationFactorDto> Factors);

public sealed record OptimizationFactorItemDto(
    string Code,
    string Label,
    int Weight,
    double Score,
    string Note);

public sealed record SuggestedSlotRecommendationDto(
    string Slot,
    double Score,
    string Label,
    string BlockDetail,
    IReadOnlyList<string> Tags,
    IReadOnlyList<OptimizationFactorItemDto> Breakdown);

public sealed record AlternativeSlotDto(
    string Slot,
    double Score,
    IReadOnlyList<string> Tags);

public sealed record RecommendationHoldDto(
    string Type,
    string Reason);

public sealed record RecommendedSlotDto(
    string Slot,
    double Score,
    IReadOnlyList<string> Tags);

public sealed record RecommendationResponseDto(
    SuggestedSlotRecommendationDto Suggested,
    IReadOnlyList<AlternativeSlotDto> Alternatives,
    RecommendationHoldDto? Hold = null,
    string? RuleId = null,
    RecommendedSlotDto? Recommended = null);

public sealed record SlotScoreRequest(
    string ContainerNo,
    string Type,
    string Slot);
