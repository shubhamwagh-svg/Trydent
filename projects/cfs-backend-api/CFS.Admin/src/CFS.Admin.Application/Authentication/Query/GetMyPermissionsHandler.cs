using Ardalis.Result;
using CFS.Admin.Application.Abstractions;
using CFS.Admin.Application.Common;
using CFS.Admin.Application.Sites;
using CFS.Admin.Domain;
using FluentValidation;
using Mapster;
using MediatR;

namespace CFS.Admin.Application.Authentication;

public sealed class GetMyPermissionsHandler(ICurrentUser currentUser) : IRequestHandler<GetMyPermissionsQuery, Result<PermissionsDto>>
{
    public Task<Result<PermissionsDto>> Handle(GetMyPermissionsQuery request, CancellationToken ct) =>
        Task.FromResult(Result<PermissionsDto>.Success(new(currentUser.Roles, currentUser.Permissions)));
}
