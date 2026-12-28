namespace CFS.Admin.Application.Permissions;

public sealed record PermissionItemDto(string Code, string Label);

public sealed record PermissionGroupDto(
    string GroupCode,
    string GroupName,
    string? Icon,
    string Portal,
    IReadOnlyList<PermissionItemDto> Permissions);
