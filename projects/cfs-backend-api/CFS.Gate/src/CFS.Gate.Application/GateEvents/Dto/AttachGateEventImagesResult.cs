namespace CFS.Gate.Application.GateEvents.Dto;

public sealed record AttachGateEventImagesResult(
    Guid EventId,
    string VisitId,
    int UploadedImagesCount,
    IReadOnlyList<ImageSummaryDto> Images,
    bool? IsTaskCreated = null,
    string? TaskCreationError = null,
    IReadOnlyList<GateInTaskStatusDto>? TaskStatuses = null);
