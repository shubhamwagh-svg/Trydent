using CFS.Integration.Domain.Enums;

namespace CFS.Integration.Domain.Entities;

public sealed class IntegrationPartner
{
    private IntegrationPartner() { }

    public Guid Id { get; private set; }
    public Guid? ClientId { get; private set; }
    public Guid? SiteId { get; private set; }
    public string Code { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public string ExpectedSender { get; private set; } = string.Empty;
    public string ExpectedReceiver { get; private set; } = string.Empty;
    public string ApiKeySha256 { get; private set; } = string.Empty;
    public string? CallbackUrl { get; private set; }
    public WebhookAuthType WebhookAuthType { get; private set; }
    public string? WebhookSecretName { get; private set; }
    public string ApiKeyHeaderName { get; private set; } = "X-API-Key";
    public bool IsActive { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public static IntegrationPartner Create(
        string code,
        string name,
        string expectedSender,
        string expectedReceiver,
        string apiKeySha256,
        Guid? clientId,
        Guid? siteId,
        string? callbackUrl,
        WebhookAuthType webhookAuthType,
        string? webhookSecretName,
        string? apiKeyHeaderName,
        DateTimeOffset now)
    {
        return new IntegrationPartner
        {
            Id = Guid.NewGuid(),
            Code = code.Trim(),
            Name = name.Trim(),
            ExpectedSender = expectedSender.Trim(),
            ExpectedReceiver = expectedReceiver.Trim(),
            ApiKeySha256 = apiKeySha256.Trim().ToUpperInvariant(),
            ClientId = clientId,
            SiteId = siteId,
            CallbackUrl = string.IsNullOrWhiteSpace(callbackUrl) ? null : callbackUrl.Trim(),
            WebhookAuthType = webhookAuthType,
            WebhookSecretName = string.IsNullOrWhiteSpace(webhookSecretName) ? null : webhookSecretName.Trim(),
            ApiKeyHeaderName = string.IsNullOrWhiteSpace(apiKeyHeaderName) ? "X-API-Key" : apiKeyHeaderName.Trim(),
            IsActive = true,
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    public void UpdateCallback(string? callbackUrl, WebhookAuthType authType, string? secretName, string? headerName, DateTimeOffset now)
    {
        CallbackUrl = string.IsNullOrWhiteSpace(callbackUrl) ? null : callbackUrl.Trim();
        WebhookAuthType = authType;
        WebhookSecretName = string.IsNullOrWhiteSpace(secretName) ? null : secretName.Trim();
        ApiKeyHeaderName = string.IsNullOrWhiteSpace(headerName) ? "X-API-Key" : headerName.Trim();
        UpdatedAt = now;
    }
}
