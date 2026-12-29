using Ardalis.Result;
using CFS.Admin.Application.Abstractions;
using CFS.Admin.Application.Common;
using CFS.Admin.Domain;
using FluentValidation;
using MediatR;

namespace CFS.Admin.Application.Users;

public sealed class AssignSiteRoleCommandValidator : AbstractValidator<AssignSiteRoleCommand>
{
    public AssignSiteRoleCommandValidator()
    {
        RuleFor(x => x.UserId).NotEmpty(); RuleFor(x => x.SiteId).NotEmpty(); RuleFor(x => x.Role).NotEmpty();
    }
}
