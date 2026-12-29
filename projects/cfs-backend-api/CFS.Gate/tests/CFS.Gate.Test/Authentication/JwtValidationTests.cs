using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using CFS.Gate.Api.Authentication;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace CFS.Gate.Test;

public sealed class JwtValidationTests
{
    [Fact]
    public void ValidRs256AdminTokenIsAccepted()
    {
        using var rsa = RSA.Create(2048);
        var key = new RsaSecurityKey(rsa) { KeyId = "cfs-admin-rsa-1" };
        var token = CreateToken(key, "CFS.Admin", "cfs-api", DateTime.UtcNow.AddMinutes(5));
        var parameters = ParametersFor(key);

        var handler = new JwtSecurityTokenHandler { MapInboundClaims = false };
        var principal = handler.ValidateToken(token, parameters, out _);

        Assert.Equal("user-1", principal.FindFirst("sub")?.Value);
    }

    [Fact]
    public void UnknownKidIsRejected()
    {
        using var signer = RSA.Create(2048);
        using var validator = RSA.Create();
        validator.ImportParameters(signer.ExportParameters(false));

        var signingKey = new RsaSecurityKey(signer) { KeyId = "unknown-key" };
        var configuredKey = new RsaSecurityKey(validator) { KeyId = "cfs-admin-rsa-1" };
        var token = CreateToken(signingKey, "CFS.Admin", "cfs-api", DateTime.UtcNow.AddMinutes(5));

        Assert.ThrowsAny<SecurityTokenException>(() =>
            new JwtSecurityTokenHandler().ValidateToken(token, ParametersFor(configuredKey), out _));
    }

    private static string CreateToken(
        SecurityKey signingKey,
        string issuer,
        string audience,
        DateTime expires)
    {
        var descriptor = new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity([new Claim("sub", "user-1")]),
            Issuer = issuer,
            Audience = audience,
            NotBefore = DateTime.UtcNow.AddMinutes(-1),
            Expires = expires,
            SigningCredentials = new SigningCredentials(
                signingKey,
                SecurityAlgorithms.RsaSha256)
        };

        var handler = new JwtSecurityTokenHandler();
        return handler.WriteToken(handler.CreateToken(descriptor));
    }

    private static TokenValidationParameters ParametersFor(SecurityKey key)
    {
        var options = new JwtOptions
        {
            Issuer = "CFS.Admin",
            Audience = "cfs-api",
            ClockSkewSeconds = 0
        };

        return JwtTokenValidationParametersFactory.Create(options, [key]);
    }
}
