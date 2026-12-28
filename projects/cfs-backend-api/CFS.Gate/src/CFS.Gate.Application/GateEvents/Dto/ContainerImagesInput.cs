namespace CFS.Gate.Application.GateEvents.Dto;

public sealed record ContainerImagesInput(
    string ContainerNumber,
    IReadOnlyList<ImageInput> Images,
    decimal? ContainerNumberConfidence = null,
    string? Size = null,
    string? Position = null);
