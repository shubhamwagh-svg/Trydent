namespace CFS.Alerts.Application.Reports;

public sealed record ReportRuleDto(
    string Field,
    string Op,
    string? Value);

public sealed record CustomReportDto(
    string Id,
    string Name,
    string? Description,
    string Source,
    IReadOnlyList<string> Cols,
    string Period,
    DateTimeOffset? DateFrom,
    DateTimeOffset? DateTo,
    IReadOnlyList<ReportRuleDto> Rules,
    IReadOnlyList<string> GroupBys,
    string Chart,
    string SortBy,
    bool Asc,
    string Format,
    string? Schedule,
    IReadOnlyList<string> Recipients,
    string CreatedBy,
    string CreatedByName,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record ReportColumnMetaDto(
    string Key,
    string Label,
    string Kind);

public sealed record ReportGroupSummaryDto(
    string Label,
    int Count);

public sealed record ReportQueryResultDto(
    IReadOnlyList<ReportColumnMetaDto> Columns,
    IReadOnlyList<Dictionary<string, object?>> Items,
    IReadOnlyList<ReportGroupSummaryDto> Groups,
    int Page,
    int PageSize,
    int TotalCount);

public sealed record ReportScheduleDto(
    string Id,
    string Name,
    string Kind,
    string Report,
    string ReportName,
    string Frequency,
    string Time,
    int Day,
    string Timezone,
    string Format,
    IReadOnlyList<string> Recipients,
    bool Active,
    DateTimeOffset? LastRunAt,
    string? LastRunStatus,
    DateTimeOffset? NextRunAt,
    string CreatedBy,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record RunNowAcceptedDto(
    string LogId,
    string ScheduleId,
    string Status,
    DateTimeOffset QueuedAt);

public sealed record RetryAcceptedDto(
    string LogId,
    string Status);

public sealed record DeliveryRecipientLogDto(
    string Email,
    string Status,
    DateTimeOffset? SentAt,
    string? ProviderMessageId,
    string? ErrorMessage);

public sealed record ReportDeliveryLogDto(
    string LogId,
    string ScheduleId,
    string ScheduleName,
    string Kind,
    string Report,
    string Trigger,
    string Format,
    int RowCount,
    string? FileName,
    long FileSizeBytes,
    string Status,
    bool MailSent,
    int SentCount,
    int FailedCount,
    IReadOnlyList<DeliveryRecipientLogDto> Recipients,
    DateTimeOffset StartedAt,
    DateTimeOffset? CompletedAt,
    long DurationMs,
    string? ErrorMessage,
    int RetryCount,
    string TriggeredBy);

public sealed record ReportQuerySpec(
    string Source,
    IReadOnlyList<string> Cols,
    string Period,
    DateTimeOffset? DateFrom,
    DateTimeOffset? DateTo,
    IReadOnlyList<ReportRuleDto> Rules,
    IReadOnlyList<string> GroupBys,
    string? SortBy,
    bool Asc,
    int Page,
    int PageSize,
    string Timezone = "Asia/Kolkata");
