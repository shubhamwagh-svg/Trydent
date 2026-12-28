namespace CFS.YardOps.Application.Tasks.DTOs;

public sealed record CascadingStepDto(
    int Seq,
    string ContainerNo,
    string From,
    string To,
    string Priority,
    string? SuggestedFinal = null,
    bool Final = false);

public sealed record CascadingPlanDto(
    string Target,
    string TempArea,
    IReadOnlyList<CascadingStepDto> Steps);

public sealed record GroupTaskItemDto(
    string Id,
    int Seq,
    string Status,
    string ContainerNo,
    string Source,
    string Destination,
    bool Unlocked,
    string? BlockedByStep,
    IReadOnlyList<string> DependsOn);

public sealed record TaskGroupDetailsDto(
    string GroupId,
    IReadOnlyList<GroupTaskItemDto> Tasks);

