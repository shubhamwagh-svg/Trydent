namespace CFS.Admin.Api.Endpoints.Users;

public sealed class GetUsersRequest
{
    public Guid? ClientId { get; set; }
    public Guid? SiteId { get; set; }
    public int? Page { get; set; }
    public int? PageSize { get; set; }
    public string? Sort { get; set; }
    public string? Search { get; set; }
    public string? Status { get; set; }
    public int? RoleId { get; set; }
    public string? Role { get; set; }
    public DateTimeOffset? From { get; set; }
    public DateTimeOffset? To { get; set; }
}
