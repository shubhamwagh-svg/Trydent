namespace CFS.Integration.Infrastructure.Configuration;
public sealed class IntegrationWorkerOptions
{
    public const string Section = "Workers";
    public bool Enabled { get; init; } = true;
    public int PollIntervalSeconds { get; init; } = 5;
    public int BatchSize { get; init; } = 50;
    public int WebhookTimeoutSeconds { get; init; } = 30;
}
