namespace CFS.Admin.Domain;

public abstract class Entity 
{ 
    public long DatabaseId { get; set; } 
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow; 
    public DateTimeOffset? UpdatedAt { get; set; } 
}
