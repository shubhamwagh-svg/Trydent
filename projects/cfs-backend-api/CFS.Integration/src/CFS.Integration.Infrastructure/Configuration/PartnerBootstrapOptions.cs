namespace CFS.Integration.Infrastructure.Configuration;

public sealed class PartnerBootstrapOptions
{
    public const string Section = "PartnerBootstrap";
    public bool Enabled { get; init; } = true;
    public string Code { get; init; } = "sarveshwar-cfs";
    public string Name { get; init; } = "Sarveshwar CFS";
    public string ExpectedSender { get; init; } = "Sarveshwar-CFS";
    public string ExpectedReceiver { get; init; } = "Prosper-SYMS";
    public string? ApiKey { get; init; }
    public Guid? ClientId { get; init; }
    public Guid? SiteId { get; init; }
    public string? CallbackUrl { get; init; }
    public string WebhookAuthType { get; init; } = "HmacSha256";
    public string? WebhookSecretName { get; init; }
    public string ApiKeyHeaderName { get; init; } = "X-API-Key";
    public string[] Events { get; init; } =
    [
        "container.arrived", "container.moved", "container.on_truck",
        "container.departed", "container.exception", "task.completed", "hold.changed"
    ];
}
