namespace CFS.Alerts.Application.Reports;

public sealed record GeneratedReportFile(
    string FileName,
    string ContentType,
    byte[] Content,
    string EffectiveFormat,
    bool WasCompressed = false);

public sealed record ReportEmailMessage(
    string LogId,
    string ScheduleName,
    string RecipientEmail,
    string Format,
    int RowCount,
    string DateLabel,
    GeneratedReportFile Attachment);

public sealed record EmailSendAttemptResult(
    bool Succeeded,
    string? ProviderMessageId,
    string? ErrorMessage);

public sealed record ReportDispatchJob(
    string LogId,
    string ScheduleId,
    IReadOnlyList<string>? OverrideRecipients = null);

public interface IReportQueryExecutor
{
    Task<ReportQueryResultDto> QueryAsync(
        Guid clientId,
        Guid siteId,
        ReportQuerySpec spec,
        CancellationToken ct = default);

    Task<IReadOnlyList<Dictionary<string, object?>>> QueryAllForExportAsync(
        Guid clientId,
        Guid siteId,
        ReportQuerySpec spec,
        int maxRows,
        CancellationToken ct = default);
}

public interface IReportFileGenerator
{
    GeneratedReportFile Generate(
        string baseFileName,
        string format,
        IReadOnlyList<ReportColumnMetaDto> columns,
        IReadOnlyList<Dictionary<string, object?>> rows,
        IReadOnlyList<ReportGroupSummaryDto>? groups,
        string timezone);
}

public interface IReportEmailSender
{
    Task<EmailSendAttemptResult> SendReportEmailAsync(
        ReportEmailMessage message,
        CancellationToken ct = default);
}

public interface IReportDispatchQueue
{
    ValueTask EnqueueAsync(ReportDispatchJob job, CancellationToken ct = default);
}
