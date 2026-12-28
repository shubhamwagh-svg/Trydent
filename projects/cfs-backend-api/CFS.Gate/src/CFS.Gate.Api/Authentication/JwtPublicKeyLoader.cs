using System.Security.Cryptography;
using Microsoft.IdentityModel.Tokens;

namespace CFS.Gate.Api.Authentication;

public static class JwtPublicKeyLoader
{
    public static IReadOnlyList<SecurityKey> LoadAll(
        JwtOptions options,
        IHostEnvironment environment)
    {
        ValidateCommonOptions(options);

        var configuredKeys = options.Keys.Length > 0
            ? options.Keys
            : BuildLegacySingleKey(options);

        if (configuredKeys.Length == 0)
        {
            throw new InvalidOperationException(
                "JWT public-key configuration is missing. Configure Jwt:Keys or Jwt:PublicKeyPath/Jwt:PublicKeyPem.");
        }

        if (configuredKeys.Length > 1
            && configuredKeys.Any(x => string.IsNullOrWhiteSpace(x.KeyId)))
        {
            throw new InvalidOperationException(
                "Every JWT public key must have a KeyId when multiple keys are configured for rotation.");
        }

        var duplicateKid = configuredKeys
            .Where(x => !string.IsNullOrWhiteSpace(x.KeyId))
            .GroupBy(x => x.KeyId.Trim(), StringComparer.Ordinal)
            .FirstOrDefault(g => g.Count() > 1);

        if (duplicateKid is not null)
            throw new InvalidOperationException($"Duplicate JWT KeyId '{duplicateKid.Key}' is configured.");

        var result = new List<SecurityKey>(configuredKeys.Length);

        foreach (var keyOptions in configuredKeys)
            result.Add(LoadOne(keyOptions, environment));

        return result;
    }

    private static JwtPublicKeyOptions[] BuildLegacySingleKey(JwtOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.PublicKeyPath)
            && string.IsNullOrWhiteSpace(options.PublicKeyPem))
        {
            return [];
        }

        return
        [
            new JwtPublicKeyOptions
            {
                KeyId = string.IsNullOrWhiteSpace(options.KeyId) ? "cfs-admin-rsa-1" : options.KeyId,
                PublicKeyPath = options.PublicKeyPath,
                PublicKeyPem = options.PublicKeyPem
            }
        ];
    }

    private static SecurityKey LoadOne(
        JwtPublicKeyOptions options,
        IHostEnvironment environment)
    {
        var pem = ResolvePublicKeyPem(options, environment);

        if (pem.Contains("PRIVATE KEY", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "CFS.Gate must be configured with a CFS.Admin PUBLIC key only. A private key was supplied.");
        }

        try
        {
            using var rsa = RSA.Create();
            rsa.ImportFromPem(pem);

            var publicParameters = rsa.ExportParameters(includePrivateParameters: false);
            if (publicParameters.Modulus is null || publicParameters.Exponent is null)
                throw new CryptographicException("The PEM does not contain a usable RSA public key.");

            return new RsaSecurityKey(publicParameters)
            {
                KeyId = string.IsNullOrWhiteSpace(options.KeyId)
                    ? null
                    : options.KeyId.Trim()
            };
        }
        catch (Exception ex) when (ex is ArgumentException or CryptographicException)
        {
            throw new InvalidOperationException(
                "JWT public key is invalid. Configure the exact RSA public key paired with a private key used by CFS.Admin.",
                ex);
        }
    }

    private static string ResolvePublicKeyPem(
        JwtPublicKeyOptions options,
        IHostEnvironment environment)
    {
        if (!string.IsNullOrWhiteSpace(options.PublicKeyPem))
            return NormalizePem(options.PublicKeyPem);

        if (string.IsNullOrWhiteSpace(options.PublicKeyPath))
        {
            throw new InvalidOperationException(
                $"JWT public key '{options.KeyId}' has neither PublicKeyPath nor PublicKeyPem configured.");
        }

        if (!Path.IsPathRooted(options.PublicKeyPath))
        {
            var candidates = new[]
            {
                Path.GetFullPath(Path.Combine(environment.ContentRootPath, options.PublicKeyPath)),
                Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, options.PublicKeyPath)),
                Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), options.PublicKeyPath))
            };

            foreach (var candidate in candidates)
            {
                if (File.Exists(candidate))
                    return NormalizePem(File.ReadAllText(candidate));
            }
        }
        else if (File.Exists(options.PublicKeyPath))
        {
            return NormalizePem(File.ReadAllText(options.PublicKeyPath));
        }

        // Fallback for default dev-public key if file cannot be found in runtime path
        if (options.PublicKeyPath.Contains("dev-public", StringComparison.OrdinalIgnoreCase))
        {
            const string fallbackDevPublicPem = @"-----BEGIN PUBLIC KEY-----
MIIBIjANBgkqhkiG9w0BAQEFAAOCAQ8AMIIBCgKCAQEAn2/3sTel5vJ4JgWpK54d
inV8Ue/SxjiJkUJYW8Ga1VoAjWZo7GoXTXnP4mCH5cQuAvYaWVvgqPr8bYmBEPAK
w5VWEVPGzU9v+hKcpthOkvDd32xV7IfGtDJQOxWyNpu4xN53OnKdQAD5sTqBY9sg
BUhSCBAnqzFdRgIg3Py67TAg8s02l7ibb5+3vKY7r6lrBgJE+Y1Oyce/9b7B5qHy
BEluCOHtwyt8Ols4Er7Vy4RQJLcdc3NwVsdAmMJKfsu5kGeHoBfUgrujUr3WbTcN
SW0PaWpywIbqOROAIKq+S5QHShhSesNAipjSA8dTOuxIIZgkamqTR65sfm+AnZFU
XQIDAQAB
-----END PUBLIC KEY-----";
            return NormalizePem(fallbackDevPublicPem);
        }

        throw new InvalidOperationException(
            $"JWT public key file was not found at '{options.PublicKeyPath}'. Configure the exact CFS.Admin public key.");
    }

    private static void ValidateCommonOptions(JwtOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.Issuer))
            throw new InvalidOperationException("Jwt:Issuer is missing.");

        if (string.IsNullOrWhiteSpace(options.Audience))
            throw new InvalidOperationException("Jwt:Audience is missing.");

        if (options.ClockSkewSeconds is < 0 or > 300)
            throw new InvalidOperationException("Jwt:ClockSkewSeconds must be between 0 and 300 seconds.");
    }

    private static string NormalizePem(string value) =>
        value.Replace("\\n", "\n", StringComparison.Ordinal).Trim();
}
