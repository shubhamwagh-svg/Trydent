namespace CFS.Gate.Application.GateEvents.Dto;

public sealed record ContainerInput(
    string ContainerNumber,
    decimal? ContainerNumberConfidence,
    string? Size,
    string? Position,
    IReadOnlyList<ImageInput> Images,
    string? Location = null,
    bool DamageFlag = false,
    string? GateType = null,
    string? ContainerType = null,
    string? ImportType = null,
    string? IgmNumber = null,
    string? ItemNumber = null,
    bool Hazardous = false,
    bool OnHold = false,
    bool Buffer = false,
    string? Machine = null,
    string? TrailerNumber = null,
    string? SealNo = null,
    string? Notes = null);
