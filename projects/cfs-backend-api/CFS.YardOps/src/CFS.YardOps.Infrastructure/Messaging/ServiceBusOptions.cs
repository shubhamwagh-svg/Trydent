namespace CFS.YardOps.Infrastructure.Messaging;

public sealed class ServiceBusOptions
{
    public const string Section = "ServiceBus";

    public string ConnectionString { get; set; } = string.Empty;
    public string EntityName { get; set; } = "yardops-events";

    public static bool IsConfigured(string? connectionString)
        => !string.IsNullOrWhiteSpace(connectionString)
            && !connectionString.Contains("REPLACE", StringComparison.OrdinalIgnoreCase);
}