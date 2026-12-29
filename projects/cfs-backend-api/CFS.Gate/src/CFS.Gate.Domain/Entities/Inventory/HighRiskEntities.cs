using System.Net.Mail;
using CFS.Gate.Domain.Exceptions;

namespace CFS.Gate.Domain.Entities.Inventory;

public static class HighRiskConstants
{
    public static readonly IReadOnlyList<string> Categories =
    [
        "Expensive Material",
        "Specific Customer",
        "Fragile / Sensitive",
        "Other"
    ];

    public const string ActionAdded = "Added to High Risk";
    public const string ActionUpdated = "Updated";
    public const string ActionRemoved = "Removed from High Risk";
    public const string ActionAlertTriggered = "Alert Triggered";

    public const string DeliverySent = "SENT";
    public const string DeliveryPartial = "PARTIAL";
    public const string DeliveryFailed = "FAILED";
    public const string DeliveryPending = "PENDING";

    public static string NormalizeContainerNo(string? containerNo)
    {
        if (string.IsNullOrWhiteSpace(containerNo))
        {
            return string.Empty;
        }

        return new string(containerNo
            .Where(c => !char.IsWhiteSpace(c))
            .Select(char.ToUpperInvariant)
            .ToArray());
    }

    public static string ValidateAndNormalizeCategory(string? rawCategory)
    {
        if (string.IsNullOrWhiteSpace(rawCategory))
        {
            throw new DomainRuleException("Category is required.");
        }

        var trimmed = rawCategory.Trim();
        var match = Categories.FirstOrDefault(c => string.Equals(c, trimmed, StringComparison.OrdinalIgnoreCase));
        return match ?? throw new DomainRuleException(
            $"Category must be one of: {string.Join(", ", Categories)}.");
    }

    public static string? ValidateAndNormalizeSubject(string? subject)
    {
        if (string.IsNullOrWhiteSpace(subject))
        {
            return null;
        }

        var trimmed = subject.Trim();
        if (trimmed.Length > 200)
        {
            throw new DomainRuleException("Subject cannot exceed 200 characters.");
        }

        return trimmed;
    }

    public static string? ValidateAndNormalizeNotes(string? notes)
    {
        if (string.IsNullOrWhiteSpace(notes))
        {
            return null;
        }

        var trimmed = notes.Trim();
        if (trimmed.Length > 500)
        {
            throw new DomainRuleException("Notes cannot exceed 500 characters.");
        }

        return trimmed;
    }

    public static IReadOnlyList<string> ValidateAndNormalizeEmails(IEnumerable<string>? rawEmails)
    {
        var list = (rawEmails ?? [])
            .Select(e => e?.Trim() ?? string.Empty)
            .Where(e => !string.IsNullOrWhiteSpace(e))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (list.Count == 0)
        {
            throw new DomainRuleException("At least one valid alert email address is required.");
        }

        foreach (var email in list)
        {
            try
            {
                var parsed = new MailAddress(email);
                if (!string.Equals(parsed.Address, email, StringComparison.OrdinalIgnoreCase))
                {
                    throw new DomainRuleException($"Invalid email address '{email}'.");
                }
            }
            catch (FormatException)
            {
                throw new DomainRuleException($"Invalid email address '{email}'.");
            }
        }

        return list;
    }
}

public sealed class HighRiskContainer
{
    private HighRiskContainer() { }

    public Guid Id { get; private set; }
    public Guid SiteId { get; private set; }
    public Guid? ClientId { get; private set; }
    public string ContainerNo { get; private set; } = string.Empty;
    public string Category { get; private set; } = string.Empty;
    public string? Subject { get; private set; }
    public string EmailsJson { get; private set; } = "[]";
    public string? Notes { get; private set; }
    public bool IsActive { get; private set; } = true;
    public string CreatedBy { get; private set; } = "system";
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public string? RemovedBy { get; private set; }
    public DateTimeOffset? RemovedAt { get; private set; }

    public static HighRiskContainer Create(
        Guid? clientId,
        Guid siteId,
        string containerNo,
        string category,
        string? subject,
        string emailsJson,
        string? notes,
        string createdBy,
        DateTimeOffset now)
    {
        if (siteId == Guid.Empty)
        {
            throw new DomainRuleException("SiteId is required.");
        }

        var normalizedContainer = HighRiskConstants.NormalizeContainerNo(containerNo);
        if (string.IsNullOrWhiteSpace(normalizedContainer) || normalizedContainer.Length > 32)
        {
            throw new DomainRuleException("Valid containerNo (1-32 chars) is required.");
        }

        return new HighRiskContainer
        {
            Id = Guid.NewGuid(),
            SiteId = siteId,
            ClientId = clientId is { } cid && cid != Guid.Empty ? cid : null,
            ContainerNo = normalizedContainer,
            Category = HighRiskConstants.ValidateAndNormalizeCategory(category),
            Subject = HighRiskConstants.ValidateAndNormalizeSubject(subject),
            EmailsJson = string.IsNullOrWhiteSpace(emailsJson) ? "[]" : emailsJson,
            Notes = HighRiskConstants.ValidateAndNormalizeNotes(notes),
            IsActive = true,
            CreatedBy = string.IsNullOrWhiteSpace(createdBy) ? "system" : createdBy.Trim(),
            CreatedAt = now.ToUniversalTime(),
            UpdatedAt = now.ToUniversalTime()
        };
    }

    public void UpdateDetails(
        Guid? clientId,
        string category,
        string? subject,
        string emailsJson,
        string? notes,
        DateTimeOffset now)
    {
        if (!ClientId.HasValue && clientId is { } cid && cid != Guid.Empty)
        {
            ClientId = cid;
        }

        Category = HighRiskConstants.ValidateAndNormalizeCategory(category);
        Subject = HighRiskConstants.ValidateAndNormalizeSubject(subject);
        EmailsJson = string.IsNullOrWhiteSpace(emailsJson) ? "[]" : emailsJson;
        Notes = HighRiskConstants.ValidateAndNormalizeNotes(notes);
        UpdatedAt = now.ToUniversalTime();
    }

    public void Reactivate(
        Guid? clientId,
        string category,
        string? subject,
        string emailsJson,
        string? notes,
        string actor,
        DateTimeOffset now)
    {
        UpdateDetails(clientId, category, subject, emailsJson, notes, now);
        IsActive = true;
        RemovedBy = null;
        RemovedAt = null;
        if (!string.IsNullOrWhiteSpace(actor))
        {
            CreatedBy = actor.Trim();
        }
    }

    public void SoftRemove(string removedBy, DateTimeOffset now)
    {
        IsActive = false;
        RemovedBy = string.IsNullOrWhiteSpace(removedBy) ? "system" : removedBy.Trim();
        RemovedAt = now.ToUniversalTime();
        UpdatedAt = now.ToUniversalTime();
    }
}

public sealed class HighRiskContainerLog
{
    private HighRiskContainerLog() { }

    public Guid Id { get; private set; }
    public Guid HighRiskId { get; private set; }
    public Guid SiteId { get; private set; }
    public string ContainerNo { get; private set; } = string.Empty;
    public string Action { get; private set; } = string.Empty;
    public string? EventType { get; private set; }
    public string PerformedBy { get; private set; } = "system";
    public string Details { get; private set; } = string.Empty;
    public bool? MailSent { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public static HighRiskContainerLog Create(
        Guid highRiskId,
        Guid siteId,
        string containerNo,
        string action,
        string? eventType,
        string performedBy,
        string details,
        bool? mailSent,
        DateTimeOffset now)
    {
        return new HighRiskContainerLog
        {
            Id = Guid.NewGuid(),
            HighRiskId = highRiskId,
            SiteId = siteId,
            ContainerNo = HighRiskConstants.NormalizeContainerNo(containerNo),
            Action = action.Trim(),
            EventType = string.IsNullOrWhiteSpace(eventType) ? null : eventType.Trim().ToUpperInvariant(),
            PerformedBy = string.IsNullOrWhiteSpace(performedBy) ? "system" : performedBy.Trim(),
            Details = details.Trim(),
            MailSent = mailSent,
            CreatedAt = now.ToUniversalTime()
        };
    }
}

public sealed class HighRiskAlertDelivery
{
    private HighRiskAlertDelivery() { }

    public Guid Id { get; private set; }
    public Guid HighRiskId { get; private set; }
    public Guid SiteId { get; private set; }
    public string ContainerNo { get; private set; } = string.Empty;
    public string EventType { get; private set; } = string.Empty;
    public DateTimeOffset EventAt { get; private set; }
    public string Status { get; private set; } = HighRiskConstants.DeliveryPending;
    public string RecipientsJson { get; private set; } = "[]";
    public string? ErrorMessage { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public static HighRiskAlertDelivery Create(
        Guid highRiskId,
        Guid siteId,
        string containerNo,
        string eventType,
        DateTimeOffset eventAt,
        string status,
        string recipientsJson,
        string? errorMessage,
        DateTimeOffset now)
    {
        return new HighRiskAlertDelivery
        {
            Id = Guid.NewGuid(),
            HighRiskId = highRiskId,
            SiteId = siteId,
            ContainerNo = HighRiskConstants.NormalizeContainerNo(containerNo),
            EventType = string.IsNullOrWhiteSpace(eventType) ? "EVENT" : eventType.Trim().ToUpperInvariant(),
            EventAt = eventAt.ToUniversalTime(),
            Status = status.Trim().ToUpperInvariant(),
            RecipientsJson = string.IsNullOrWhiteSpace(recipientsJson) ? "[]" : recipientsJson,
            ErrorMessage = string.IsNullOrWhiteSpace(errorMessage) ? null : errorMessage.Trim(),
            CreatedAt = now.ToUniversalTime()
        };
    }
}
