using CFS.Gate.Application.GateEvents.Dto;

namespace CFS.Gate.Api.Endpoints.GateEvents;

public sealed record AttachGateEventImagesResponse(
    Guid EventId,
    string VisitId,
    int UploadedImagesCount,
    IReadOnlyList<GateEventImageDto> Images,
    bool? IsTaskCreated = null,
    string? TaskCreationError = null,
    IReadOnlyList<GateInTaskStatusDto>? TaskStatuses = null);
