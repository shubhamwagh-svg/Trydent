using Ardalis.Result;
using MediatR;

namespace CFS.Admin.Application.Roles;

public sealed record CreateRoleCommand(
    string DisplayName,
    string? Description,
    string Scope,
    int? CopyPermissionsFromRoleId = null,
    IReadOnlyList<string>? Permissions = null) : IRequest<Result<RoleDto>>;
