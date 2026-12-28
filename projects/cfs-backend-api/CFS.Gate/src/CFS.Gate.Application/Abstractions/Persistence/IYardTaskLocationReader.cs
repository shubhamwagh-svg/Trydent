namespace CFS.Gate.Application.Abstractions.Persistence;

public sealed record ContainerTaskLocationInfo(
    string TaskId,
    string ContainerNo,
    string Destination,
    string? Source,
    string Status,
    string? TaskType,
    DateTimeOffset CreatedAt);

public interface IYardTaskLocationReader
{
    Task<Dictionary<string, ContainerTaskLocationInfo>> GetLatestTaskLocationsAsync(
        Guid clientId,
        Guid siteId,
        IReadOnlyCollection<string>? containerNumbers,
        CancellationToken ct);

    Task ReleasePlacementsOnGateOutAsync(
        Guid clientId,
        Guid siteId,
        IReadOnlyCollection<string> containerNumbers,
        DateTimeOffset releasedAt,
        string? eventId,
        CancellationToken ct,
        string? visitNumber = null) => Task.CompletedTask;

    Task ExecuteRenameWithCoordinatorAsync(
        Guid clientId,
        Guid siteId,
        string oldContainerNo,
        string newContainerNo,
        string actorName,
        string reason,
        Func<Task> commitGateTransactionAsync,
        CancellationToken ct) => commitGateTransactionAsync();

    Task<Dictionary<string, string>> GetBlockZonesAsync(
        Guid siteId,
        CancellationToken ct) => Task.FromResult(new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase));

    Task<Dictionary<string, ContainerTaskLocationInfo>> GetUpdatedTaskLocationsAsync(
        Guid clientId,
        Guid siteId,
        DateTimeOffset updatedSinceUtc,
        CancellationToken ct) => Task.FromResult(new Dictionary<string, ContainerTaskLocationInfo>(StringComparer.OrdinalIgnoreCase));

    Task<IReadOnlyList<YardDropEventHistoryInfo>> GetYardDropEventsHistoryAsync(
        Guid clientId,
        Guid siteId,
        IReadOnlyCollection<string>? containerNumbers,
        CancellationToken ct) => Task.FromResult<IReadOnlyList<YardDropEventHistoryInfo>>([]);
}

public sealed record YardDropEventHistoryInfo(
    string ContainerNo,
    DateTimeOffset At,
    string? FromSlot,
    string ToSlot,
    string By,
    string? TaskId);
