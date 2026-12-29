namespace CFS.YardOps.Application.Tasks.DTOs;

public sealed record ContainerGateDto(
    string Status,
    string? TruckNo,
    string? DriverName,
    DateTimeOffset? At);

public sealed record ContainerHoldDto(
    string Type,
    string Reason,
    DateTimeOffset? Since = null);

public sealed record ContainerSearchResultDto(
    string ContainerNo,
    string SizeType,
    string Source, // GATE, YARD, BOTH
    string? Location,
    ContainerGateDto? Gate);

public sealed record ContainerDetailDto(
    string ContainerNo,
    string SizeType,
    string? Location,
    string? LocationDetail,
    ContainerHoldDto? Hold,
    IReadOnlyList<string> Above,
    string? PhotoUrl,
    ContainerGateDto? Gate,
    string? Cycle = null,
    string? ContainerType = null,
    string? Tier = null);

public sealed record ContainerHoldsResponse(
    IReadOnlyList<ContainerHoldDto> Holds);

