namespace CFS.Admin.Api.Endpoints.Clients;

public sealed class CreateClientRequest
{
    public string Name { get; set; } = string.Empty;
    public string? Code { get; set; }
    public string? Domain { get; set; }
    public string? ContactName { get; set; }
    public string? ContactEmail { get; set; }
    public string? ContactPhone { get; set; }
    public string? PlanId { get; set; }
    public DateTimeOffset? SubscriptionStart { get; set; }
    public DateTimeOffset? SubscriptionEnd { get; set; }
    public string? Status { get; set; }
    public int? InitialSiteCount { get; set; }
}
