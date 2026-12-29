namespace CFS.Admin.Domain;

public sealed class AuditLog 
{
    public long Id { get; set; } 
    public Guid? ActorUserId { get; set; } 
    public required string Action { get; set; } 
    public required string EntityType { get; set; } 
    public string? EntityId { get; set; } 
    public Guid? ClientId { get; set; } 
    public Guid? SiteId { get; set; } 
    public string? Detail { get; set; } 
    public string? IpAddress { get; set; } 
    public string? UserAgent { get; set; } 
    public string? CorrelationId { get; set; } 
    public DateTimeOffset Timestamp { get; set; } = DateTimeOffset.UtcNow; }
