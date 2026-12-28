using Ardalis.Result;
using CFS.Admin.Application.Abstractions;
using CFS.Admin.Application.Common;
using CFS.Admin.Domain;
using FluentValidation;
using MediatR;

namespace CFS.Admin.Application.Users;

public sealed class UpdateUserCommandValidator : AbstractValidator<UpdateUserCommand>
{
    public UpdateUserCommandValidator()
    {
        RuleFor(x => x.UserId).NotEmpty();
        RuleFor(x => x.FirstName).NotEmpty().MaximumLength(100);
        RuleFor(x => x.LastName).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Email).EmailAddress().When(x => !string.IsNullOrWhiteSpace(x.Email));
        RuleFor(x => x.MobileNumber).MaximumLength(30);

        RuleForEach(x => x.SiteRoles).ChildRules(item =>
        {
            item.RuleFor(x => x.SiteId).NotEmpty();
            item.RuleFor(x => x.Role).NotEmpty().MaximumLength(100);
        });

        RuleFor(x => x.SiteRoles)
            .Must(assignments => assignments is null || assignments
                .GroupBy(x => new { x.SiteId, Role = x.Role.Trim().ToUpperInvariant() })
                .All(x => x.Count() == 1))
            .WithMessage("Duplicate SiteId/Role assignments are not allowed.");
    }
}
