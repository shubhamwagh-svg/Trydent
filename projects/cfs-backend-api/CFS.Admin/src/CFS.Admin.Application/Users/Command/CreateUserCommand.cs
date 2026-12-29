using Ardalis.Result;
using CFS.Admin.Application.Abstractions;
using CFS.Admin.Application.Common;
using CFS.Admin.Domain;
using FluentValidation;
using MediatR;

namespace CFS.Admin.Application.Users;

public sealed record CreateUserCommand(
    string UserName,
    string Password,
    string FirstName,
    string LastName,
    string? Email,
    string? MobileNumber,
    Guid? ClientId = null,
    Guid? SiteId = null,
    string? Role = null,
    IReadOnlyList<UserSiteAssignmentInput>? SiteRoles = null) : IRequest<Result<UserCreatedDto>>;
