using Ardalis.Result;
using CFS.Admin.Application.Abstractions;
using CFS.Admin.Application.Common;
using CFS.Admin.Domain;
using FluentValidation;
using MediatR;

namespace CFS.Admin.Application.Users;

public sealed record UpdateUserCommand(
    Guid UserId,
    string FirstName,
    string LastName,
    string? Email,
    string? MobileNumber,
    string? Designation = null,
    string? Status = null,
    IReadOnlyList<UserSiteAssignmentInput>? SiteRoles = null) : IRequest<Result>;
