using CFS.Admin.Domain;

namespace CFS.Admin.Application.Abstractions;

public interface IAuthenticationSettings
{
    int RefreshTokenDays { get; }
    int PasswordResetTokenMinutes { get; }
}
