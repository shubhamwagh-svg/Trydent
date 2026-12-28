using Microsoft.IdentityModel.Tokens;

namespace CFS.Integration.Api.Authentication;

public static class JwtTokenValidationParametersFactory
{
    public static TokenValidationParameters Create(JwtOptions jwt, SecurityKey key) =>
        new()
        {
            ValidateIssuer = true,
            ValidIssuer = jwt.Issuer,
            ValidateAudience = true,
            ValidAudience = jwt.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = key,
            ValidateLifetime = true,
            RequireExpirationTime = true,
            ClockSkew = TimeSpan.FromMinutes(1),
            NameClaimType = "unique_name",
            RoleClaimType = "role"
        };
}
