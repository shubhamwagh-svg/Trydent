namespace CFS.Integration.Infrastructure.Configuration;

public sealed class ServiceBusOptions
{
    public const string Section = "ServiceBus";
    public string? ConnectionString { get; init; }
    public string? FullyQualifiedNamespace { get; init; }
    public string BusinessEventsTopic { get; init; } = "cfs-business-events";
    public string IntegrationSubscription { get; init; } = "integration-webhooks";
    public string GateCommandsQueue { get; init; } = "gate-commands";
    public int PrefetchCount { get; init; } = 20;
    public int MaxConcurrentCalls { get; init; } = 4;
}
