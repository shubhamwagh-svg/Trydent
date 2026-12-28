namespace CFS.Alerts.Infrastructure.Notifications;

public sealed class NotificationOptions
{
    public const string Section = "Notifications";

    public SmtpNotificationOptions Email { get; set; } = new();
    public SmsNotificationOptions Sms { get; set; } = new();
}

public sealed class SmtpNotificationOptions
{
    public bool Enabled { get; set; }
    public string Host { get; set; } = string.Empty;
    public int Port { get; set; } = 587;
    public bool EnableSsl { get; set; } = true;
    public string UserName { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string FromAddress { get; set; } = "alerts@cfs-portal.local";
    public string FromName { get; set; } = "CFS Alerts";
    public string[] DefaultRecipients { get; set; } = [];
    public string[] ExcludedRecipients { get; set; } = [];
}

public sealed class SmsNotificationOptions
{
    public bool Enabled { get; set; }
    public string WebhookUrl { get; set; } = string.Empty;
    public string ApiKeyHeader { get; set; } = "X-Api-Key";
    public string ApiKey { get; set; } = string.Empty;
    public string SenderId { get; set; } = "CFSALT";
}
