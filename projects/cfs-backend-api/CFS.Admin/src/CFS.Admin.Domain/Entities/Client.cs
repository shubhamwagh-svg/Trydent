namespace CFS.Admin.Domain;

public sealed class Client : Entity 
{ 
    public Guid Id { get; set; } = Guid.CreateVersion7(); 
    public required string Name { get; set; } 
    public string? Code { get; set; }
    public string? Domain { get; set; }
    public string? LogoKey { get; set; }
    public string? ContactName { get; set; }
    public string? ContactEmail { get; set; }
    public string? ContactPhone { get; set; }
    public string? PlanId { get; set; }
    public DateTimeOffset? SubscriptionStart { get; set; }
    public DateTimeOffset? SubscriptionEnd { get; set; }
    public string Status { get; set; } = "Active";
    public string? CreatedBy { get; set; }
    public string? UpdatedBy { get; set; }
    public bool IsActive { get; set; } = true; 
    public List<Site> Sites { get; set; } = []; 
}
