namespace CFS.YardOps.Domain.Entities;

public sealed class YardTaskBulkUpload
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ClientId { get; set; }
    public Guid SiteId { get; set; }

    public string FileName { get; set; } = string.Empty;
    public string? FileContent { get; set; }
    public string UploadedBy { get; set; } = string.Empty;
    public DateTimeOffset UploadedAt { get; set; } = DateTimeOffset.UtcNow;

    public int TotalRecords { get; set; }
    public int CreatedCount { get; set; }
    public int RejectedCount { get; set; }
    public int FailedCount { get; set; }

    public string CreatedTasksJson { get; set; } = "[]";
    public string RejectedRowsJson { get; set; } = "[]";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
