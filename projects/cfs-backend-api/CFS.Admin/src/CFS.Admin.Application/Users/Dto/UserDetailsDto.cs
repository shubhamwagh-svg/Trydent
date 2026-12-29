using Ardalis.Result;
using CFS.Admin.Application.Abstractions;
using CFS.Admin.Application.Common;
using CFS.Admin.Domain;
using FluentValidation;
using MediatR;

namespace CFS.Admin.Application.Users;

public sealed record UserDetailsDto(Guid Id, string UserName, string FirstName, string LastName, string? Email, string? MobileNumber, bool IsActive, bool IsSystemAdmin, IReadOnlyList<UserClientRoleDto> ClientRoles, IReadOnlyList<UserSiteRoleDto> SiteRoles);
