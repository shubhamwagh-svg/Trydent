using CFS.Gate.Application.Abstractions.Security;
using CFS.Gate.Application.Abstractions.Services;
using CFS.Gate.Application.GateEvents.Dto;
using Microsoft.Extensions.DependencyInjection;

namespace CFS.Gate.Application.GateEvents.Command;

internal sealed record GateInAutoTaskContainerInput(
    string ContainerNumber,
    string? Size,
    string? ContainerType,
    string? Machine,
    string? Notes,
    string? Cycle = null,
    string? CargoStatus = null,
    string? MovementCategory = null,
    string? SpecialHandling = null);

internal sealed record GateInAutoTaskBatchResult(
    bool? IsTaskCreated,
    string? TaskCreationError,
    IReadOnlyList<GateInTaskStatusDto>? TaskStatuses)
{
    public static readonly GateInAutoTaskBatchResult None = new(null, null, null);
}

internal static class GateInAutoTaskHelper
{
    /// <summary>
    /// Verifies the site's live AutoTask setting via ISiteAutoTaskReader ("on" vs "off") and,
    /// when enabled, generates Gate-In DROP tasks for the given containers without rolling back Gate persistence.
    /// </summary>
    public static async Task<GateInAutoTaskBatchResult> ProcessGateInContainersAsync(
        IServiceProvider? serviceProvider,
        IRequestContextAccessor requestContext,
        Guid clientId,
        Guid siteId,
        string visitNumber,
        DateTimeOffset capturedAt,
        string? sourceEventId,
        IReadOnlyList<GateInAutoTaskContainerInput> containers,
        bool skipIfOpenTaskExists,
        CancellationToken ct)
    {
        var yardOpsTaskCreator = serviceProvider?.GetService<IYardOpsTaskCreator>();
        if (yardOpsTaskCreator is null)
        {
            return GateInAutoTaskBatchResult.None;
        }

        var authHeader = requestContext.GetAuthorizationHeader();
        var siteAutoTaskReader = serviceProvider?.GetService<ISiteAutoTaskReader>();
        if (siteAutoTaskReader is not null)
        {
            bool autoTaskEnabled;
            try
            {
                autoTaskEnabled = await siteAutoTaskReader.IsAutoTaskEnabledAsync(siteId, authHeader, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                return new GateInAutoTaskBatchResult(
                    IsTaskCreated: false,
                    TaskCreationError: $"Failed to verify site AutoTask setting: {ex.Message}",
                    TaskStatuses: []);
            }

            if (!autoTaskEnabled)
            {
                return new GateInAutoTaskBatchResult(
                    IsTaskCreated: false,
                    TaskCreationError: null,
                    TaskStatuses: []);
            }
        }

        var taskStatuses = new List<GateInTaskStatusDto>();
        var seenContainers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var createdBy = requestContext.GetUserName();

        foreach (var container in containers)
        {
            var normalizedContainerNo = NormalizeIdentifier(container.ContainerNumber);
            if (string.IsNullOrWhiteSpace(normalizedContainerNo) || !seenContainers.Add(normalizedContainerNo))
            {
                continue;
            }

            try
            {
                if (skipIfOpenTaskExists)
                {
                    var existingTaskId = await yardOpsTaskCreator.FindOpenGateInDropTaskIdAsync(
                        clientId,
                        siteId,
                        normalizedContainerNo,
                        ct);

                    if (!string.IsNullOrWhiteSpace(existingTaskId))
                    {
                        taskStatuses.Add(new GateInTaskStatusDto(
                            normalizedContainerNo,
                            IsTaskCreated: true,
                            TaskId: existingTaskId,
                            UsedFallback: false,
                            ErrorMessage: null));
                        continue;
                    }
                }

                var resolvedCycle = !string.IsNullOrWhiteSpace(container.Cycle)
                    ? container.Cycle.Trim().ToUpperInvariant()
                    : "IMPORT";

                var taskResult = await yardOpsTaskCreator.CreateGateInDropTaskAsync(
                    new GateInTaskRequest(
                        clientId,
                        siteId,
                        createdBy,
                        visitNumber,
                        normalizedContainerNo,
                        container.Size,
                        container.ContainerType,
                        resolvedCycle,
                        container.Machine,
                        container.Notes,
                        capturedAt,
                        sourceEventId,
                        authHeader,
                        container.CargoStatus,
                        container.MovementCategory,
                        container.SpecialHandling,
                        AutoSuggestDestination: true),
                    ct);

                taskStatuses.Add(new GateInTaskStatusDto(
                    normalizedContainerNo,
                    taskResult.Succeeded,
                    taskResult.TaskId,
                    taskResult.UsedFallback,
                    taskResult.Succeeded
                        ? null
                        : (string.IsNullOrWhiteSpace(taskResult.Error)
                            ? "Task creation failed."
                            : taskResult.Error)));
            }
            catch (Exception ex)
            {
                // Best-effort task creation so Gate-In persistence is never rolled back.
                taskStatuses.Add(new GateInTaskStatusDto(
                    normalizedContainerNo,
                    IsTaskCreated: false,
                    TaskId: null,
                    UsedFallback: false,
                    ErrorMessage: $"Task creation error: {ex.Message}"));
            }
        }

        bool? isTaskCreated = taskStatuses.Count > 0
            ? taskStatuses.All(x => x.IsTaskCreated)
            : null;
        var failedTaskErrors = taskStatuses
            .Where(x => !x.IsTaskCreated && !string.IsNullOrWhiteSpace(x.ErrorMessage))
            .Select(x => $"{x.ContainerNumber}: {x.ErrorMessage}")
            .ToArray();
        string? taskCreationError = failedTaskErrors.Length > 0
            ? string.Join("; ", failedTaskErrors)
            : null;

        return new GateInAutoTaskBatchResult(isTaskCreated, taskCreationError, taskStatuses);
    }

    private static string NormalizeIdentifier(string value) =>
        new(value.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
}
