using FluentValidation;

namespace CFS.Admin.Application.Common;

public static class PasswordRules
{
    public static IRuleBuilderOptions<T, string> StrongPassword<T>(this IRuleBuilder<T, string> rule) => rule
        .NotEmpty()
        .MinimumLength(8)
        .Matches("[A-Z]").WithMessage("Password must contain an upper-case letter.")
        .Matches("[a-z]").WithMessage("Password must contain a lower-case letter.")
        .Matches("[0-9]").WithMessage("Password must contain a number.")
        .Matches("[^a-zA-Z0-9]").WithMessage("Password must contain a special character.");
}
