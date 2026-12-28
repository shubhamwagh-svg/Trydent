namespace CFS.YardOps.Application.YardEvents;

public sealed record YardEventImageUploadWorkItem(
    Guid ClientId,
    Guid SiteId,
    Guid? ActorUserId,
    string? ActorName,
    Guid EventId,
    string? MachineId,
    IReadOnlyList<ImageInput> Images);

/// <summary>
/// Queues image upload and event attachment work to run asynchronously after a single POST /api/yard-events
/// commits core event and task state to PostgreSQL.
/// </summary>
public interface IYardEventImageQueue
{
    ValueTask EnqueueAsync(YardEventImageUploadWorkItem item, CancellationToken ct = default);
}

public interface IYardEventImageAttachmentService
{
    Task AttachImagesAsync(YardEventImageUploadWorkItem item, CancellationToken ct = default);
}
