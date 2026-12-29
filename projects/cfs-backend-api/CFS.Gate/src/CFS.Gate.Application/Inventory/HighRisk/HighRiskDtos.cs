namespace CFS.Gate.Application.Inventory.HighRisk;

public sealed record HighRiskLogItemDto(
    string Id,
    DateTimeOffset At,
    string Action,
    string By,
    string? EventType,
    string Details,
    bool? MailSent,
    string? ErrorMessage = null);

public sealed record HighRiskContainerDto(
    string Id,
    string ContainerNo,
    string Category,
    string? Subject,
    IReadOnlyList<string> Emails,
    string? Notes,
    bool IsActive,
    string CreatedBy,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<HighRiskLogItemDto> Logs);

public sealed record HighRiskCountsDto(
    int Total,
    int Expensive,
    int Customer,
    int Recipients);

public sealed record HighRiskListResponseDto(
    IReadOnlyList<HighRiskContainerDto> Items,
    int Page,
    int PageSize,
    int TotalCount,
    HighRiskCountsDto Counts);

public sealed record HighRiskLookupItemDto(
    string ContainerNo,
    string Category);

public sealed record HighRiskLookupResponseDto(
    IReadOnlyList<HighRiskLookupItemDto> Items);

public sealed record HighRiskLogsResponseDto(
    IReadOnlyList<HighRiskLogItemDto> Items,
    int Page,
    int PageSize,
    int TotalCount);

public sealed record HighRiskRecipientOutcomeDto(
    string Email,
    string Status,
    DateTimeOffset? SentAt,
    string? ErrorMessage);

public sealed record HighRiskAlertDeliveryItemDto(
    string LogId,
    string ContainerNo,
    string EventType,
    DateTimeOffset EventAt,
    string Status,
    bool MailSent,
    IReadOnlyList<HighRiskRecipientOutcomeDto> Recipients,
    string? ErrorMessage);

public sealed record HighRiskAlertDeliveriesResponseDto(
    IReadOnlyList<HighRiskAlertDeliveryItemDto> Items,
    int Page,
    int PageSize,
    int TotalCount);

public sealed record HighRiskActivityEventNotification(
    Guid ClientId,
    Guid SiteId,
    string ContainerNo,
    string EventType,
    string Details,
    string Actor,
    DateTimeOffset OccurredAt,
    string? Location = null,
    string? AuthorizationHeader = null);
