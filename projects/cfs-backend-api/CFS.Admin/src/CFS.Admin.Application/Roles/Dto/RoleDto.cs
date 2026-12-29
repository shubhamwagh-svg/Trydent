namespace CFS.Admin.Application.Roles;

public sealed record RoleDto(
    int Id,
    string Name,
    string DisplayName,
    string Scope,
    string? Description,
    bool IsSystem,
    bool FullAccess,
    int UserCount,
    IReadOnlyList<string> Permissions);
