using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using CFS.Admin.Application.Abstractions;

namespace CFS.Admin.Infrastructure;

public sealed class PasswordResetNotifier(
    IOptions<SmtpOptions> smtpOptions,
    IOptions<PasswordResetOptions> resetOptions,
    IHostEnvironment environment,
    ILogger<PasswordResetNotifier> logger) : IPasswordResetNotifier
{
    public async Task SendAsync(string recipient, string userName, string rawToken, CancellationToken ct = default)
    {
        var smtp = smtpOptions.Value;
        var reset = resetOptions.Value;
        var url = $"{reset.ResetUrlBase}?token={Uri.EscapeDataString(rawToken)}";

        if (string.IsNullOrWhiteSpace(smtp.Host))
        {
            if (!environment.IsDevelopment())
                throw new InvalidOperationException("SMTP is not configured. Configure Smtp:Host and credentials for production password reset delivery.");
            logger.LogWarning("DEVELOPMENT ONLY password reset for {UserName}: {ResetUrl}", userName, url);
            return;
        }

        using var message = new MailMessage(smtp.From, recipient)
        {
            Subject = "CFS password reset",
            Body = $"A password reset was requested for {userName}. This link expires shortly.\n\n{url}\n\nIf you did not request this, ignore this email.",
            IsBodyHtml = false
        };
        using var client = new SmtpClient(smtp.Host, smtp.Port)
        {
            EnableSsl = smtp.EnableSsl,
            Credentials = string.IsNullOrWhiteSpace(smtp.UserName) ? CredentialCache.DefaultNetworkCredentials : new NetworkCredential(smtp.UserName, smtp.Password)
        };
        ct.ThrowIfCancellationRequested();
        await client.SendMailAsync(message, ct);
    }
}
