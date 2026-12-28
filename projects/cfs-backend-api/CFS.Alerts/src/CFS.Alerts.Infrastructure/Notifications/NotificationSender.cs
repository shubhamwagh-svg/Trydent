using System.Net;
using System.Net.Http.Json;
using System.Net.Mail;
using CFS.Alerts.Application.Abstractions;
using CFS.Alerts.Application.Alerts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CFS.Alerts.Infrastructure.Notifications;

public sealed class NotificationSender(
    IOptions<NotificationOptions> options,
    IHttpClientFactory httpClientFactory,
    ILogger<NotificationSender> logger,
    IConfiguration? configuration = null) : INotificationSender
{
    public async Task<NotificationResult> SendAsync(NotificationRequest request, CancellationToken ct = default)
    {
        if (!AlertGenerationToggle.IsEnabled(configuration))
        {
            logger.LogDebug(
                "Notification skipped (Alerts:Enabled is false) for {AlertNumber} -> {Channel}:{Recipient}.",
                request.AlertNumber, request.Channel, request.Recipient);
            return new NotificationResult(true, "SKIPPED");
        }

        var opts = options.Value;
        var channel = request.Channel.Trim().ToLowerInvariant();

        if (channel == "email")
        {
            var excluded = opts.Email.ExcludedRecipients ?? [];
            if (excluded.Any(e => string.Equals(e?.Trim(), request.Recipient.Trim(), StringComparison.OrdinalIgnoreCase)))
            {
                logger.LogInformation(
                    "Email notification skipped (recipient '{Recipient}' is in ExcludedRecipients) for {AlertNumber}.",
                    request.Recipient, request.AlertNumber);
                return new NotificationResult(true, "SKIPPED");
            }

            if (!opts.Email.Enabled || string.IsNullOrWhiteSpace(opts.Email.Host) || !IsDeliverableEmail(request.Recipient))
            {
                logger.LogInformation(
                    "Email notification skipped (provider disabled or non-routable recipient '{Recipient}') for {AlertNumber}: {Subject}",
                    request.Recipient, request.AlertNumber, request.Subject);
                return new NotificationResult(true, "SKIPPED");
            }

            try
            {
                var password = string.Concat((opts.Email.Password ?? string.Empty).Where(c => !char.IsWhiteSpace(c)));
                using var client = new SmtpClient(opts.Email.Host, opts.Email.Port)
                {
                    EnableSsl = opts.Email.EnableSsl,
                    DeliveryMethod = SmtpDeliveryMethod.Network,
                    UseDefaultCredentials = false,
                    Timeout = 15000
                };
                if (!string.IsNullOrWhiteSpace(opts.Email.UserName))
                {
                    client.Credentials = new NetworkCredential(opts.Email.UserName.Trim(), password);
                }

                var isHtml = request.Body.TrimStart().StartsWith("<", StringComparison.Ordinal);
                using var msg = new MailMessage(
                    new MailAddress(opts.Email.FromAddress.Trim(), opts.Email.FromName),
                    new MailAddress(request.Recipient.Trim()))
                {
                    Subject = request.Subject,
                    Body = request.Body,
                    IsBodyHtml = isHtml
                };

                await client.SendMailAsync(msg, ct);
                logger.LogInformation("Email alert {AlertNumber} sent to {Recipient} via {Host}:{Port}.",
                    request.AlertNumber, request.Recipient, opts.Email.Host, opts.Email.Port);
                return new NotificationResult(true, "SENT");
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Failed to send email notification for {AlertNumber} to {Recipient}", request.AlertNumber, request.Recipient);
                return new NotificationResult(false, "FAILED", ex.Message);
            }
        }

        if (channel == "sms")
        {
            if (!opts.Sms.Enabled || string.IsNullOrWhiteSpace(opts.Sms.WebhookUrl))
            {
                logger.LogInformation(
                    "SMS notification recorded (provider disabled) for {AlertNumber} -> {Recipient}: {Subject}",
                    request.AlertNumber, request.Recipient, request.Subject);
                return new NotificationResult(true, "SKIPPED");
            }

            try
            {
                var client = httpClientFactory.CreateClient("SmsProvider");
                using var req = new HttpRequestMessage(HttpMethod.Post, opts.Sms.WebhookUrl)
                {
                    Content = JsonContent.Create(new
                    {
                        sender = opts.Sms.SenderId,
                        to = request.Recipient,
                        message = $"{request.Subject} - {request.Body}",
                        alertId = request.AlertNumber
                    })
                };

                if (!string.IsNullOrWhiteSpace(opts.Sms.ApiKey))
                {
                    req.Headers.TryAddWithoutValidation(opts.Sms.ApiKeyHeader, opts.Sms.ApiKey);
                }

                using var resp = await client.SendAsync(req, ct);
                if (resp.IsSuccessStatusCode)
                {
                    return new NotificationResult(true, "SENT");
                }

                return new NotificationResult(false, "FAILED", $"HTTP {(int)resp.StatusCode}");
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Failed to send SMS notification for {AlertNumber} to {Recipient}", request.AlertNumber, request.Recipient);
                return new NotificationResult(false, "FAILED", ex.Message);
            }
        }

        return new NotificationResult(true, "SENT");
    }

    internal static bool IsDeliverableEmail(string? email)
    {
        if (string.IsNullOrWhiteSpace(email)) return false;
        var trimmed = email.Trim();
        var at = trimmed.IndexOf('@');
        if (at <= 0 || at == trimmed.Length - 1) return false;

        var domain = trimmed[(at + 1)..].ToLowerInvariant();
        if (!domain.Contains('.')) return false;

        string[] blockedSuffixes = [".local", ".cfs", ".internal", ".localhost", ".test", ".invalid", ".example"];
        if (blockedSuffixes.Any(s => domain.EndsWith(s, StringComparison.Ordinal))) return false;
        if (domain is "example.com" or "example.org" or "example.net") return false;

        return true;
    }
}
