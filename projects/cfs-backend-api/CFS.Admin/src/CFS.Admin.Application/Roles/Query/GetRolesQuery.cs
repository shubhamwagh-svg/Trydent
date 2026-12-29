using Ardalis.Result;
using MediatR;

namespace CFS.Admin.Application.Roles;

public sealed record GetRolesQuery(string? Scope = null) : IRequest<Result<IReadOnlyList<RoleDto>>>;
