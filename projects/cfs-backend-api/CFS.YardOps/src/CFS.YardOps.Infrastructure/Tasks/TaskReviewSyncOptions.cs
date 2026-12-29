namespace CFS.YardOps.Infrastructure.Tasks;

public sealed class TaskReviewSyncOptions
{
    public const string Section = "TaskReviewSync";

    public bool Enabled { get; set; } = true;

    public int IntervalSeconds { get; set; } = 30;
}
