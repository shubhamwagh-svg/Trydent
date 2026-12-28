using System.Text.Json;

namespace CFS.YardOps.Application.Tasks.DTOs;

public sealed record RuleDto(
    string Id,
    string Name,
    string Category,
    string? Description,
    IReadOnlyList<string> ContainerTypes,
    IReadOnlyList<string> ContainerSizes,
    IReadOnlyList<string> MovementCategories,
    IReadOnlyList<string> SpecialHandling,
    IReadOnlyList<string> Blocks,
    Dictionary<string, List<string>> Slots,
    int GroundSlots,
    string Priority,
    bool Active,
    string? Icon,
    string? Tone,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<string>? ParkingLocations = null,
    Dictionary<string, List<string>>? ParkingLocationsByBlock = null,
    string? BayName = null,
    string? ParkingLocationName = null);

public sealed class SaveRuleRequest
{
    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = "Container Types";
    public string? Description { get; set; }
    public List<string>? ContainerTypes { get; set; }
    public List<string>? ContainerSizes { get; set; }
    public List<string>? MovementCategories { get; set; }
    public List<string>? SpecialHandling { get; set; }
    public List<string> Blocks { get; set; } = [];
    public Dictionary<string, List<string>>? Slots { get; set; }
    public int GroundSlots { get; set; }
    public string Priority { get; set; } = "Medium";
    public bool Active { get; set; } = true;
    public string? Icon { get; set; }
    public string? Tone { get; set; }
    public List<string>? ParkingLocations { get; set; }
    public Dictionary<string, List<string>>? ParkingLocationsByBlock { get; set; }
    public string? BayName { get; set; }
    public string? ParkingLocationName { get; set; }
}

public sealed class PatchRuleStatusRequest
{
    public bool Active { get; set; }
}

public sealed record RuleSummaryDto(
    string Id,
    string Name,
    string Priority,
    bool Active);

public sealed record RuleTabCountsDto(
    int All,
    int ContainerTypes,
    int MovementCategories,
    int SpecialHandling,
    int Active,
    int Inactive);

public sealed record RulesListResponse(
    IReadOnlyList<RuleDto> Items,
    int TotalCount,
    RuleTabCountsDto TabCounts,
    int Page,
    int PageSize,
    int TotalPages);

public sealed record RuleOptionsDto(
    IReadOnlyList<string> ContainerTypes,
    IReadOnlyList<string> ContainerSizes,
    IReadOnlyList<string> MovementCategories,
    IReadOnlyList<string> SpecialHandling,
    IReadOnlyList<string> Priorities);

public sealed record SlotAllocationDto(
    string Slot,
    string RuleId,
    string RuleName);

public sealed record YardBlockDto(
    string Block,
    int TotalSlots,
    int EmptySlots);

public sealed record PolygonPointDto(
    double Lat,
    double Lng);

public sealed class TaskDisplaySettingsPayload
{
    public JsonElement? Settings { get; set; }
}

