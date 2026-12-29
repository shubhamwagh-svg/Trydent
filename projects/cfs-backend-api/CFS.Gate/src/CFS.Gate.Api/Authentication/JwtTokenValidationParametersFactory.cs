using Microsoft.IdentityModel.Tokens;

namespace CFS.Gate.Api.Authentication;

public static class JwtTokenValidationParametersFactory
{
    public static TokenValidationParameters Create(
        JwtOptions options,
        IReadOnlyList<SecurityKey> signingKeys)
    {
        if (signingKeys.Count == 0)
            throw new InvalidOperationException("At least one JWT issuer signing key is required.");

        var keys = signingKeys.ToArray();

        return new TokenValidationParameters
        {
            RequireSignedTokens = true,
            RequireExpirationTime = true,

            ValidateIssuerSigningKey = true,
            IssuerSigningKeyResolver = (_, _, kid, _) => ResolveByKid(keys, kid),

            ValidateIssuer = true,
            ValidIssuer = options.Issuer,

            ValidateAudience = true,
            ValidAudience = options.Audience,

            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(options.ClockSkewSeconds),

            // CFS.Admin currently issues RS256 tokens. Do not silently accept a
            // different algorithm even if another compatible key is configured.
            ValidAlgorithms = [SecurityAlgorithms.RsaSha256],

            NameClaimType = "name",
            RoleClaimType = "role"
        };
    }

    private static IEnumerable<SecurityKey> ResolveByKid(
        IReadOnlyList<SecurityKey> keys,
        string? kid)
    {
        if (string.IsNullOrWhiteSpace(kid))
        {
            var unnamed = keys.Where(key => string.IsNullOrWhiteSpace(key.KeyId)).ToArray();
            return unnamed.Length > 0 ? unnamed : keys;
        }

        return keys.Where(key =>
            string.Equals(key.KeyId, kid, StringComparison.OrdinalIgnoreCase));
    }
}
