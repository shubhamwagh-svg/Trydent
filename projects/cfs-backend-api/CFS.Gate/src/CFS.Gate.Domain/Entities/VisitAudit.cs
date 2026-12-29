using CFS.Gate.Domain.Exceptions;

namespace CFS.Gate.Domain.Entities;

public sealed class VisitAudit
{
    private VisitAudit() { }

    public Guid Id { get; private set; }
    public Guid VisitId { get; private set; }
    public Guid ClientId { get; private set; }
    public Guid SiteId { get; private set; }
    public Guid UserId { get; private set; }
    public string? UserName { get; private set; }
    public string Action { get; private set; } = "MANUAL_CORRECTION";
    public string? Notes { get; private set; }
    public string? Changes { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public string? PreviousStatus { get; private set; }
    public string? NewStatus { get; private set; }
    public string? ContainerNumber { get; private set; }
    public DateTimeOffset? ClientUpdatedAt { get; private set; }
    public string? ClientUpdatedBy { get; private set; }
    public string? Source { get; private set; }

    public static VisitAudit Create(
        Guid clientId,
        Guid siteId,
        Guid visitId,
        Guid userId,
        string? userName,
        string action,
        string? notes,
        string? changes,
        DateTimeOffset now,
        string? previousStatus = null,
        string? newStatus = null,
        string? containerNumber = null,
        DateTimeOffset? clientUpdatedAt = null,
        string? clientUpdatedBy = null,
        string? source = null)
    {
        if (clientId == Guid.Empty) throw new DomainRuleException("Client is required.");
        if (siteId == Guid.Empty) throw new DomainRuleException("Site is required.");
        if (visitId == Guid.Empty) throw new DomainRuleException("Visit is required.");
        if (userId == Guid.Empty) throw new DomainRuleException("User ID is required.");
        if (string.IsNullOrWhiteSpace(action)) throw new DomainRuleException("Action is required.");

        return new VisitAudit
        {
            Id = Guid.NewGuid(),
            ClientId = clientId,
            SiteId = siteId,
            VisitId = visitId,
            UserId = userId,
            UserName = string.IsNullOrWhiteSpace(userName) ? null : userName.Trim(),
            Action = action.Trim(),
            Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(),
            Changes = string.IsNullOrWhiteSpace(changes) ? null : changes.Trim(),
            CreatedAt = now,
            PreviousStatus = string.IsNullOrWhiteSpace(previousStatus) ? null : previousStatus.Trim(),
            NewStatus = string.IsNullOrWhiteSpace(newStatus) ? null : newStatus.Trim(),
            ContainerNumber = string.IsNullOrWhiteSpace(containerNumber) ? null : containerNumber.Trim().ToUpperInvariant(),
            ClientUpdatedAt = clientUpdatedAt?.ToUniversalTime(),
            ClientUpdatedBy = string.IsNullOrWhiteSpace(clientUpdatedBy) ? null : clientUpdatedBy.Trim(),
            Source = string.IsNullOrWhiteSpace(source) ? null : source.Trim().ToUpperInvariant()
        };
    }
}
