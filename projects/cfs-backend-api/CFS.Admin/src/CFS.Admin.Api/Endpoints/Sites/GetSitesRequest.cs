namespace CFS.Admin.Api.Endpoints.Sites;

public sealed class GetSitesRequest
{
    public Guid? ClientId { get; set; }
    public int? Page { get; set; }
    public int? PageSize { get; set; }
    public string? Sort { get; set; }
    public string? Search { get; set; }
    public string? Status { get; set; }
    public string? Region { get; set; }
    public string? Country { get; set; }
    public DateTimeOffset? From { get; set; }
    public DateTimeOffset? To { get; set; }
}
