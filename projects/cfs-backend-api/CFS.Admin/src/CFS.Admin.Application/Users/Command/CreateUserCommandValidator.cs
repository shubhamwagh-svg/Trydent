using Ardalis.Result;
using CFS.Admin.Application.Abstractions;
using CFS.Admin.Application.Common;
using CFS.Admin.Domain;
using FluentValidation;
using MediatR;

namespace CFS.Admin.Application.Users;

public sealed class CreateUserCommandValidator : AbstractValidator<CreateUserCommand>
{
    public CreateUserCommandValidator()
    {
        RuleFor(x => x.UserName).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Password).StrongPassword();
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
            .Must(HaveUniqueSiteRoleAssignments)
            .WithMessage("Duplicate SiteId/Role assignments are not allowed.");

        RuleFor(x => x.ClientId)
            .NotEmpty()
            .When(x => string.Equals(x.Role, SystemRoles.ClientAdmin, StringComparison.OrdinalIgnoreCase) && !x.SiteId.HasValue && !HasMultipleSiteAssignments(x))
            .WithMessage("ClientId is required when Role is ClientAdmin.");

        RuleFor(x => x.SiteId)
            .NotEmpty()
            .When(x => !HasMultipleSiteAssignments(x)
                && !string.IsNullOrWhiteSpace(x.Role)
                && !string.Equals(x.Role, SystemRoles.SystemAdmin, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(x.Role, SystemRoles.ClientAdmin, StringComparison.OrdinalIgnoreCase))
            .WithMessage("SiteId is required for site-scoped roles.");
    }

    private static bool HasMultipleSiteAssignments(CreateUserCommand command)
        => command.SiteRoles is { Count: > 0 };

    private static bool HaveUniqueSiteRoleAssignments(IReadOnlyList<UserSiteAssignmentInput>? assignments)
        => assignments is null || assignments
            .GroupBy(x => new { x.SiteId, Role = x.Role.Trim().ToUpperInvariant() })
            .All(x => x.Count() == 1);
}
