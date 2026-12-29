using System.Security.Cryptography;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Tokens;

namespace CFS.Alerts.Api.Authorization;

public sealed class JwtPublicKeyEntry
{
    public string? KeyId { get; set; }
    public string? PublicKeyPath { get; set; }
    public string? PublicKeyPem { get; set; }
}

public static class JwtPublicKeyLoader
{
    public static RsaSecurityKey Load(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new InvalidOperationException("Jwt:PublicKeyPath is required.");
        }

        var fullPath = Path.IsPathRooted(path)
            ? path
            : Path.Combine(AppContext.BaseDirectory, path);

        if (!File.Exists(fullPath))
        {
            throw new InvalidOperationException($"JWT public key not found: {fullPath}");
        }

        var pem = File.ReadAllText(fullPath);
        return CreateRsaSecurityKey(pem, null);
    }

    public static IReadOnlyList<SecurityKey> LoadAll(IConfiguration configuration, IHostEnvironment environment)
    {
        var entries = configuration.GetSection("Jwt:Keys").Get<JwtPublicKeyEntry[]>() ?? [];

        if (entries.Length == 0)
        {
            var singlePath = configuration["Jwt:PublicKeyPath"];
            var singlePem = configuration["Jwt:PublicKeyPem"];

            if (string.IsNullOrWhiteSpace(singlePath) && string.IsNullOrWhiteSpace(singlePem))
            {
                singlePath = "keys/dev-public.pem";
            }

            entries =
            [
                new JwtPublicKeyEntry
                {
                    KeyId = configuration["Jwt:KeyId"] ?? "cfs-admin-rsa-1",
                    PublicKeyPath = singlePath,
                    PublicKeyPem = singlePem
                }
            ];
        }

        if (entries.Length > 1 && entries.Any(x => string.IsNullOrWhiteSpace(x.KeyId)))
        {
            throw new InvalidOperationException(
                "Every JWT public key must have a KeyId when multiple keys are configured for rotation.");
        }

        var duplicateKid = entries
            .Where(x => !string.IsNullOrWhiteSpace(x.KeyId))
            .GroupBy(x => x.KeyId!.Trim(), StringComparer.Ordinal)
            .FirstOrDefault(g => g.Count() > 1);

        if (duplicateKid is not null)
        {
            throw new InvalidOperationException($"Duplicate JWT KeyId '{duplicateKid.Key}' is configured.");
        }

        var keys = new List<SecurityKey>(entries.Length);
        foreach (var entry in entries)
        {
            var pem = ResolvePublicKeyPem(entry, environment);
            keys.Add(CreateRsaSecurityKey(pem, entry.KeyId));
        }

        return keys;
    }

    private static string ResolvePublicKeyPem(JwtPublicKeyEntry entry, IHostEnvironment environment)
    {
        if (!string.IsNullOrWhiteSpace(entry.PublicKeyPem))
        {
            return NormalizePem(entry.PublicKeyPem);
        }

        if (string.IsNullOrWhiteSpace(entry.PublicKeyPath))
        {
            throw new InvalidOperationException(
                $"JWT public key '{entry.KeyId ?? "default"}' has neither PublicKeyPath nor PublicKeyPem configured.");
        }

        if (Path.IsPathRooted(entry.PublicKeyPath))
        {
            if (File.Exists(entry.PublicKeyPath))
            {
                return NormalizePem(File.ReadAllText(entry.PublicKeyPath));
            }
        }
        else
        {
            var candidates = new[]
            {
                Path.GetFullPath(Path.Combine(environment.ContentRootPath, entry.PublicKeyPath)),
                Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, entry.PublicKeyPath)),
                Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), entry.PublicKeyPath))
            };

            foreach (var candidate in candidates)
            {
                if (File.Exists(candidate))
                {
                    return NormalizePem(File.ReadAllText(candidate));
                }
            }
        }

        throw new InvalidOperationException(
            $"JWT public key file was not found at '{entry.PublicKeyPath}'. Configure the exact CFS.Admin public key.");
    }

    private static RsaSecurityKey CreateRsaSecurityKey(string pem, string? keyId)
    {
        if (pem.Contains("PRIVATE KEY", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "Private RSA keys must never be loaded by CFS.Alerts. Supply a CFS.Admin public key only.");
        }

        try
        {
            using var rsa = RSA.Create();
            rsa.ImportFromPem(pem);
            var publicParameters = rsa.ExportParameters(includePrivateParameters: false);
            if (publicParameters.Modulus is null || publicParameters.Exponent is null)
            {
                throw new CryptographicException("The PEM does not contain a usable RSA public key.");
            }

            return new RsaSecurityKey(publicParameters)
            {
                KeyId = string.IsNullOrWhiteSpace(keyId) ? null : keyId.Trim()
            };
        }
        catch (Exception ex) when (ex is ArgumentException or CryptographicException)
        {
            throw new InvalidOperationException(
                "JWT public key is invalid. Configure the exact RSA public key paired with a private key used by CFS.Admin.",
                ex);
        }
    }

    private static string NormalizePem(string value) =>
        value.Replace("\\n", "\n", StringComparison.Ordinal).Trim();
}
