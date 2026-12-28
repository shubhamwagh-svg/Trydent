using Ardalis.Result;
using MediatR;

namespace CFS.Admin.Application.Roles;

public sealed record DeleteRoleCommand(int Id) : IRequest<Result>;
