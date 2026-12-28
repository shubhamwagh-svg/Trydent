using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text;
using CFS.Integration.Application.Abstractions.Secrets;
using CFS.Integration.Domain.Entities;
using CFS.Integration.Domain.Enums;

namespace CFS.Integration.Infrastructure.Webhooks;

public sealed class PartnerWebhookClient(HttpClient httpClient, ISecretProvider secrets)
{
    public async Task<WebhookSendResult> SendAsync(IntegrationPartner partner, WebhookDelivery delivery, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(partner.CallbackUrl))
            return new WebhookSendResult(null, 0, "Partner callback URL is not configured.");

        using var request = new HttpRequestMessage(HttpMethod.Post, partner.CallbackUrl);
        request.Content = new StringContent(delivery.PayloadJson, Encoding.UTF8, "application/json");
        request.Headers.TryAddWithoutValidation("X-CFS-Event-Id", delivery.EventId);
        request.Headers.TryAddWithoutValidation("X-CFS-Correlation-Id", delivery.EventId);

        var secret = string.IsNullOrWhiteSpace(partner.WebhookSecretName)
            ? null
            : await secrets.GetSecretAsync(partner.WebhookSecretName, ct);

        switch (partner.WebhookAuthType)
        {
            case WebhookAuthType.ApiKey:
                if (string.IsNullOrWhiteSpace(secret))
                    return new WebhookSendResult(null, 0, "Webhook API key secret is missing.");
                request.Headers.TryAddWithoutValidation(partner.ApiKeyHeaderName, secret);
                break;

            case WebhookAuthType.Bearer:
                if (string.IsNullOrWhiteSpace(secret))
                    return new WebhookSendResult(null, 0, "Webhook bearer secret is missing.");
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", secret);
                break;

            case WebhookAuthType.HmacSha256:
                if (string.IsNullOrWhiteSpace(secret))
                    return new WebhookSendResult(null, 0, "Webhook HMAC secret is missing.");
                var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                request.Headers.TryAddWithoutValidation("X-CFS-Timestamp", timestamp.ToString());
                request.Headers.TryAddWithoutValidation("X-CFS-Signature",
                    WebhookSigner.CreateHmacSha256(secret, timestamp, delivery.PayloadJson));
                break;
        }

        var sw = Stopwatch.StartNew();
        try
        {
            using var response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            sw.Stop();
            return new WebhookSendResult((int)response.StatusCode, sw.ElapsedMilliseconds, null);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            sw.Stop();
            return new WebhookSendResult(408, sw.ElapsedMilliseconds, "Webhook request timed out.");
        }
        catch (HttpRequestException ex)
        {
            sw.Stop();
            return new WebhookSendResult(null, sw.ElapsedMilliseconds, ex.Message);
        }
    }
}
