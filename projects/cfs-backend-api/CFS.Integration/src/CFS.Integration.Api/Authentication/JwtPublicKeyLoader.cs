using System.Security.Cryptography;
using Microsoft.IdentityModel.Tokens;

namespace CFS.Integration.Api.Authentication;

public static class JwtPublicKeyLoader
{
    public static SecurityKey Load(JwtOptions options, IWebHostEnvironment env)
    {
        if (string.IsNullOrWhiteSpace(options.PublicKeyPath))
            throw new InvalidOperationException("Jwt:PublicKeyPath is required.");

        var path = Path.IsPathRooted(options.PublicKeyPath)
            ? options.PublicKeyPath
            : Path.Combine(env.ContentRootPath, options.PublicKeyPath);

        if (!File.Exists(path))
            throw new InvalidOperationException($"JWT public key file not found: {path}");

        var rsa = RSA.Create();
        rsa.ImportFromPem(File.ReadAllText(path));
        return new RsaSecurityKey(rsa);
    }
}
