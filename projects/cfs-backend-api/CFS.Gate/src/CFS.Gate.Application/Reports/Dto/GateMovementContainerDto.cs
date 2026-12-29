namespace CFS.Gate.Application.Reports.Dto;

public sealed record GateMovementContainerDto(
    string ContainerNumber,
    decimal? Confidence,
    string? Size,
    string? Position,
    DateTimeOffset CreatedAt);
