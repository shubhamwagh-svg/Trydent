using System.Net;
using System.Net.Mail;
using CFS.Alerts.Application.Reports;
using CFS.Alerts.Infrastructure.Notifications;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CFS.Alerts.Infrastructure.Reports;

/// <summary>
/// Dedicated SMTP sender for scheduled and on-demand report emails with CSV/XLSX attachments.
/// Intentionally decoupled from AlertGenerationToggle and alert ExcludedRecipients so report
/// recipients explicitly configured by admins always receive scheduled deliveries.
/// </summary>
public sealed class SmtpReportEmailSender(
    IOptions<NotificationOptions> notificationOptions,
    IOptions<ReportsWorkerOptions> workerOptions,
    ILogger<SmtpReportEmailSender> logger) : IReportEmailSender
{
    public async Task<EmailSendAttemptResult> SendReportEmailAsync(
        ReportEmailMessage message,
        CancellationToken ct = default)
    {
        var emailOpts = notificationOptions.Value.Email;
        var workerOpts = workerOptions.Value;

        if (!emailOpts.Enabled || string.IsNullOrWhiteSpace(emailOpts.Host))
        {
            return new EmailSendAttemptResult(
                Succeeded: false,
                ProviderMessageId: null,
                ErrorMessage: "SMTP email delivery is disabled or Notifications:Email:Host is not configured.");
        }

        if (string.IsNullOrWhiteSpace(emailOpts.FromAddress) || !MailAddress.TryCreate(emailOpts.FromAddress.Trim(), out var fromAddr))
        {
            return new EmailSendAttemptResult(
                Succeeded: false,
                ProviderMessageId: null,
                ErrorMessage: "Notifications:Email:FromAddress is missing or invalid.");
        }

        if (!MailAddress.TryCreate(message.RecipientEmail.Trim(), out var toAddr))
        {
            return new EmailSendAttemptResult(
                Succeeded: false,
                ProviderMessageId: null,
                ErrorMessage: $"Recipient email '{message.RecipientEmail}' is invalid.");
        }

        var maxRetries = Math.Clamp(workerOpts.SmtpMaxRetries, 1, 5);
        var domain = string.IsNullOrWhiteSpace(workerOpts.SmtpDomain) ? "smartyard.prosperinfotech.com" : workerOpts.SmtpDomain.Trim();
        var password = string.Concat((emailOpts.Password ?? string.Empty).Where(c => !char.IsWhiteSpace(c)));

        Exception? lastEx = null;
        for (var attempt = 1; attempt <= maxRetries; attempt++)
        {
            var messageId = $"<rpt.{message.LogId}.{Guid.NewGuid():N}@{domain}>";
            try
            {
                using var ms = new MemoryStream(message.Attachment.Content, writable: false);
                using var attachment = new Attachment(ms, message.Attachment.FileName, message.Attachment.ContentType);
                using var mail = new MailMessage(
                    new MailAddress(fromAddr.Address, string.IsNullOrWhiteSpace(emailOpts.FromName) ? "SmartYard Reports" : emailOpts.FromName),
                    toAddr)
                {
                    Subject = $"[SmartYard Report] {message.ScheduleName} ({message.DateLabel})",
                    Body = BuildEmailBody(message),
                    IsBodyHtml = false
                };
                mail.Headers.Add("Message-Id", messageId);
                mail.Attachments.Add(attachment);

                using var client = new SmtpClient(emailOpts.Host.Trim(), emailOpts.Port)
                {
                    EnableSsl = emailOpts.EnableSsl,
                    DeliveryMethod = SmtpDeliveryMethod.Network,
                    UseDefaultCredentials = false,
                    Timeout = 30_000
                };

                if (!string.IsNullOrWhiteSpace(emailOpts.UserName))
                {
                    client.Credentials = new NetworkCredential(emailOpts.UserName.Trim(), password);
                }

                await client.SendMailAsync(mail, ct);
                return new EmailSendAttemptResult(Succeeded: true, ProviderMessageId: messageId, ErrorMessage: null);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (SmtpFailedRecipientException ex) when (ex.StatusCode is SmtpStatusCode.MailboxUnavailable or SmtpStatusCode.MailboxNameNotAllowed)
            {
                logger.LogWarning(ex, "Permanent SMTP recipient failure for {LogId} -> {Recipient}", message.LogId, message.RecipientEmail);
                return new EmailSendAttemptResult(false, null, $"SMTP {(int)ex.StatusCode}: {ex.Message}");
            }
            catch (Exception ex) when (attempt < maxRetries && IsTransient(ex))
            {
                lastEx = ex;
                var backoffMs = attempt * 1500;
                logger.LogWarning(
                    ex,
                    "Transient SMTP failure on attempt {Attempt}/{MaxRetries} for {LogId} -> {Recipient}. Retrying in {Delay}ms.",
                    attempt, maxRetries, message.LogId, message.RecipientEmail, backoffMs);
                await Task.Delay(backoffMs, ct);
            }
            catch (Exception ex)
            {
                lastEx = ex;
                break;
            }
        }

        var errorMsg = lastEx is SmtpException smtpEx
            ? $"SMTP {(int)smtpEx.StatusCode}: {smtpEx.Message}"
            : (lastEx?.Message ?? "SMTP send failed.");

        logger.LogWarning(lastEx, "Failed to send report email {LogId} to {Recipient}: {Error}", message.LogId, message.RecipientEmail, errorMsg);
        return new EmailSendAttemptResult(false, null, errorMsg.Length > 950 ? errorMsg[..950] : errorMsg);
    }

    private static bool IsTransient(Exception ex) =>
        ex is SmtpException { StatusCode: SmtpStatusCode.ServiceNotAvailable or SmtpStatusCode.MailboxBusy or SmtpStatusCode.TransactionFailed or SmtpStatusCode.GeneralFailure }
            or IOException
            or TimeoutException;

    private static string BuildEmailBody(ReportEmailMessage message)
    {
        var zipNote = message.Attachment.WasCompressed
            ? "\nNote: The exported file exceeded 10 MB and was compressed as a .zip archive."
            : string.Empty;

        return
            $"SmartYard Scheduled Report: {message.ScheduleName}\n" +
            $"Date: {message.DateLabel}\n" +
            $"Format: {message.Format}\n" +
            $"Rows: {message.RowCount}\n" +
            $"Attachment: {message.Attachment.FileName}{zipNote}\n\n" +
            "This is an automated report delivery from SmartYard.";
    }
}
