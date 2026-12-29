using FluentValidation;

namespace CFS.Admin.Application.Roles;

public sealed class CreateRoleCommandValidator : AbstractValidator<CreateRoleCommand>
{
    public CreateRoleCommandValidator()
    {
        RuleFor(x => x.DisplayName)
            .NotEmpty().WithMessage("Display name is required.")
            .MaximumLength(200).WithMessage("Display name must not exceed 200 characters.");

        RuleFor(x => x.Description)
            .MaximumLength(500).WithMessage("Description must not exceed 500 characters.");

        RuleFor(x => x.Scope)
            .NotEmpty().WithMessage("Scope is required.")
            .Must(s => string.Equals(s, "Client", StringComparison.OrdinalIgnoreCase) ||
                       string.Equals(s, "Site", StringComparison.OrdinalIgnoreCase))
            .WithMessage("Scope must be either 'Client' or 'Site'.");
    }
}
