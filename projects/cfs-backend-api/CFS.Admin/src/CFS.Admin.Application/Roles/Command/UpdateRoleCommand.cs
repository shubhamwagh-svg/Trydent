using Ardalis.Result;
using MediatR;

namespace CFS.Admin.Application.Roles;

public sealed record UpdateRoleCommand(
    int Id,
    string DisplayName,
    string? Description) : IRequest<Result<RoleDto>>;
