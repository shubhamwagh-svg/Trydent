using Ardalis.Result;
using MediatR;

namespace CFS.Admin.Application.Roles;

public sealed record GetRoleByIdQuery(int Id) : IRequest<Result<RoleDto>>;
