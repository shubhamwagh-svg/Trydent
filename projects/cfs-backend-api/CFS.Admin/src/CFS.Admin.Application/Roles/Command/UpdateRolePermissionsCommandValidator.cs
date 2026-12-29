using FluentValidation;

namespace CFS.Admin.Application.Roles;

public sealed class UpdateRolePermissionsCommandValidator : AbstractValidator<UpdateRolePermissionsCommand>
{
    public UpdateRolePermissionsCommandValidator()
    {
        RuleFor(x => x.Id)
            .GreaterThan(0).WithMessage("Role ID must be greater than 0.");

        RuleFor(x => x.Permissions)
            .NotNull().WithMessage("Permissions list cannot be null.");
    }
}
