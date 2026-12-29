namespace CFS.Gate.Application.Abstractions.Services;

public sealed record GateInTaskRequest(
    Guid ClientId,
    Guid SiteId,
    string CreatedBy,
    string VisitNumber,
    string ContainerNumber,
    string? ContainerSize,
    string? ContainerType,
    string? Cycle,
    string? EquipmentId,
    string? Notes,
    DateTimeOffset CapturedAt,
    string? SourceEventId,
    string? AuthorizationHeader = null,
    string? CargoStatus = null,
    string? MovementCategory = null,
    string? SpecialHandling = null,
    bool AutoSuggestDestination = true);

public sealed record GateInTaskCreationResult(
    bool Succeeded,
    bool UsedFallback,
    string? TaskId = null,
    string? Error = null);

public interface IYardOpsTaskCreator
{
    Task<GateInTaskCreationResult> CreateGateInDropTaskAsync(
        GateInTaskRequest request,
        CancellationToken ct);

    /// <summary>
    /// Checks whether an open Gate-In DROP task already exists for the specified container.
    /// Used on PUT updates so attaching images/confidence does not create duplicate tasks.
    /// </summary>
    Task<string?> FindOpenGateInDropTaskIdAsync(
        Guid clientId,
        Guid siteId,
        string containerNumber,
        CancellationToken ct) => Task.FromResult<string?>(null);
}
