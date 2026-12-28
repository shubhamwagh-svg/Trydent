namespace CFS.Gate.Api.Authorization;

public sealed class GateAuthorizationOptions
{
    public const string Section = "Authorization";

    public Dictionary<string, string[]> RolePermissions { get; init; } =
        new(StringComparer.OrdinalIgnoreCase);

    public string[] SystemAdminPermissions { get; init; } = [];
    public string[] ClientAdminPermissions { get; init; } = [];
    public string[] SiteAdminPermissions { get; init; } = [];
    public string[] UserPermissions { get; init; } = [];

    public string[] SystemAdminClaimNames { get; init; } =
        ["super_admin", "system_admin", "is_system_admin"];

    public string[] ClientAdminClaimNames { get; init; } =
        ["client_admin", "is_client_admin"];

    public string[] SiteAdminClaimNames { get; init; } =
        ["site_admin", "is_site_admin"];

    public string[] UserClaimNames { get; init; } =
        ["user", "is_user"];
}
