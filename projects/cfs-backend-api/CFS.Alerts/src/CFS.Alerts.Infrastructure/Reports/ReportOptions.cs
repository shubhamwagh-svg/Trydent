namespace CFS.Alerts.Infrastructure.Reports;

public sealed class ReportsWorkerOptions
{
    public const string Section = "ReportsWorker";

    public bool Enabled { get; set; } = true;
    public int PollIntervalSeconds { get; set; } = 30;
    public int MaxExportRows { get; set; } = 100_000;
    public long MaxAttachmentBytes { get; set; } = 10 * 1024 * 1024;
    public int RetentionDays { get; set; } = 90;
    public int SmtpMaxRetries { get; set; } = 3;
    public string SmtpDomain { get; set; } = "smartyard.prosperinfotech.com";
}
