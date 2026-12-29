using System.Security.Cryptography;
using Microsoft.IdentityModel.Tokens;

namespace CFS.YardOps.Api.Authorization;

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

        var rsa = RSA.Create();
        rsa.ImportFromPem(File.ReadAllText(fullPath));

        return new RsaSecurityKey(rsa);
    }
}
