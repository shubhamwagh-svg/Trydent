using CFS.Gate.Application.Inventory.HighRisk;
using CFS.Gate.Domain.Entities.Inventory;

namespace CFS.Gate.Application.Abstractions.Persistence;

public interface IHighRiskContainerRepository
{
    Task<HighRiskListResponseDto> ListAsync(
        Guid siteId,
        string? query,
        string? category,
        DateTimeOffset? from,
        DateTimeOffset? to,
        bool includeInactive,
        int page,
        int pageSize,
        CancellationToken ct);

    Task<HighRiskContainerDto?> GetByContainerNoAsync(
        Guid siteId,
        string containerNo,
        bool includeInactive,
        CancellationToken ct);

    Task<HighRiskLookupResponseDto> GetLookupAsync(
        Guid siteId,
        CancellationToken ct);

    Task<HighRiskContainerDto> AddAsync(
        Guid clientId,
        Guid siteId,
        string containerNo,
        string category,
        string? subject,
        IReadOnlyList<string> emails,
        string? notes,
        string actor,
        CancellationToken ct);

    Task<HighRiskContainerDto> UpdateAsync(
        Guid clientId,
        Guid siteId,
        string containerNo,
        string category,
        string? subject,
        IReadOnlyList<string> emails,
        string? notes,
        string actor,
        CancellationToken ct);

    Task RemoveAsync(
        Guid siteId,
        string containerNo,
        string actor,
        CancellationToken ct);

    Task<HighRiskLogsResponseDto> GetContainerLogsAsync(
        Guid siteId,
        string containerNo,
        int page,
        int pageSize,
        CancellationToken ct);

    Task<HighRiskAlertDeliveriesResponseDto> GetAlertDeliveriesAsync(
        Guid siteId,
        string? containerNo,
        string? status,
        DateTimeOffset? from,
        DateTimeOffset? to,
        int page,
        int pageSize,
        CancellationToken ct);

    Task<IReadOnlyDictionary<string, string>> GetActiveFlagsForContainersAsync(
        Guid siteId,
        IReadOnlyCollection<string> normalizedContainerNos,
        CancellationToken ct);

    Task<HighRiskContainer?> GetActiveEntityAsync(
        Guid siteId,
        string containerNo,
        CancellationToken ct);

    Task RecordTriggerOutcomeAsync(
        Guid highRiskId,
        Guid siteId,
        string containerNo,
        string eventType,
        DateTimeOffset eventAt,
        string deliveryStatus,
        IReadOnlyList<HighRiskRecipientOutcomeDto> recipients,
        string? errorMessage,
        string logDetails,
        bool mailSent,
        CancellationToken ct);
}
