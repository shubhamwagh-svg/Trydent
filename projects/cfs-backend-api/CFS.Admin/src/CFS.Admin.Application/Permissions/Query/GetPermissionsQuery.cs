using Ardalis.Result;
using MediatR;

namespace CFS.Admin.Application.Permissions;

public sealed record GetPermissionsQuery(string? Portal = null) : IRequest<Result<IReadOnlyList<PermissionGroupDto>>>;
