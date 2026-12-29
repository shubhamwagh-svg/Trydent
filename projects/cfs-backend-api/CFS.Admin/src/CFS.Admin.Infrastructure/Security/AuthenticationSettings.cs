using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using CFS.Admin.Application.Abstractions;
using CFS.Admin.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace CFS.Admin.Infrastructure;

public sealed class AuthenticationSettings(IOptions<JwtOptions> jwt, IOptions<PasswordResetOptions> reset) : IAuthenticationSettings
{
    public int RefreshTokenDays => jwt.Value.RefreshTokenDays;
    public int PasswordResetTokenMinutes => reset.Value.TokenMinutes;
}
