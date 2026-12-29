using Ardalis.Result;
using MediatR;

namespace CFS.Admin.Application.Roles;

public sealed record UpdateRolePermissionsCommand(
    int Id,
    IReadOnlyList<string> Permissions) : IRequest<Result<RoleDto>>;
