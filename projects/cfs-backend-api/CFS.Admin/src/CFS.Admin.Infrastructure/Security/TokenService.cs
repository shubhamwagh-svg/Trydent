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

public sealed class TokenService : ITokenService, IJwtValidationKeyProvider, IDisposable
{
    private const string KeyId = "cfs-admin-rsa-1";
    private readonly JwtOptions _options;
    private readonly RSA _privateRsa;
    private readonly RSA _publicRsa;
    public SecurityKey ValidationKey { get; }

    public TokenService(IOptions<JwtOptions> options, IHostEnvironment environment)
    {
        _options = options.Value;
        var privatePath = ResolveKeyPath(environment.ContentRootPath, _options.PrivateKeyPath, "keys/dev-private.pem");
        var publicPath = ResolveKeyPath(environment.ContentRootPath, _options.PublicKeyPath, "keys/dev-public.pem");
        if (!File.Exists(privatePath) || !File.Exists(publicPath))
            throw new InvalidOperationException($"JWT RSA key files are missing. PrivateKeyPath: '{privatePath}', PublicKeyPath: '{publicPath}'. Configure Jwt:PrivateKeyPath and Jwt:PublicKeyPath.");
        _privateRsa = RSA.Create();
        _privateRsa.ImportFromPem(File.ReadAllText(privatePath));
        _publicRsa = RSA.Create();
        _publicRsa.ImportFromPem(File.ReadAllText(publicPath));
        ValidationKey = new RsaSecurityKey(_publicRsa) { KeyId = KeyId };
    }

    public AccessTokenValue CreateAccessToken(User user, Guid? clientId, Guid? siteId, IEnumerable<string> roles, UserAccessSnapshot? access = null)
    {
        var now = DateTime.UtcNow;
        var expires = now.AddMinutes(_options.AccessTokenMinutes);
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(JwtRegisteredClaimNames.UniqueName, user.UserName),
            new("user_name", user.UserName),
            new("first_name", user.FirstName),
            new("last_name", user.LastName),
            new("token_version", user.TokenVersion.ToString()),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };

        if (!string.IsNullOrWhiteSpace(user.Email))
            claims.Add(new Claim("email", user.Email));

        // client_id/site_id represent ONLY the active selected context.
        if (clientId.HasValue) claims.Add(new Claim("client_id", clientId.Value.ToString()));
        if (siteId.HasValue) claims.Add(new Claim("site_id", siteId.Value.ToString()));

        var roleList = roles.Distinct(StringComparer.Ordinal).ToArray();
        // `role` is the authoritative role claim used by ASP.NET/FastEndpoints.
        // ClaimTypes.Role is also emitted for backward compatibility with existing consumers.
        claims.AddRange(roleList.Select(r => new Claim("role", r)));
        claims.AddRange(roleList.Select(r => new Claim(ClaimTypes.Role, r)));
        // `role_names` is convenient for browser/mobile clients decoding the login token.
        var resolvedPermissionsList = (access?.Permissions is not null && access.Permissions.Count > 0
            ? access.Permissions.Concat(RolePermissionCatalog.Resolve(roleList))
            : RolePermissionCatalog.Resolve(roleList))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        // If any user has 'spot-requests.manage', also provide 'yard-inventory.view'
        if (resolvedPermissionsList.Contains("spot-requests.manage", StringComparer.OrdinalIgnoreCase) &&
            !resolvedPermissionsList.Contains("yard-inventory.view", StringComparer.OrdinalIgnoreCase))
        {
            resolvedPermissionsList.Add("yard-inventory.view");
        }

        claims.AddRange(resolvedPermissionsList.Select(p => new Claim("permission", p)));

        // Login/refresh tokens carry the complete assigned access snapshot without overloading active context claims.
        if (access is not null)
        {
            claims.AddRange(access.ClientIds.Distinct().Select(id => new Claim("client_ids", id.ToString())));
            claims.AddRange(access.SiteIds.Distinct().Select(id => new Claim("site_ids", id.ToString())));
            claims.AddRange(access.ClientRoles.Select(x => new Claim("client_role", $"{x.ClientId}|{x.Role}")));
            claims.AddRange(access.SiteRoles.Select(x => new Claim("site_role", $"{x.SiteId}|{x.Role}")));
        }

        var credentials = new SigningCredentials(new RsaSecurityKey(_privateRsa) { KeyId = KeyId }, SecurityAlgorithms.RsaSha256);
        var jwt = new JwtSecurityToken(_options.Issuer, _options.Audience, claims, now, expires, credentials);
        return new AccessTokenValue(new JwtSecurityTokenHandler().WriteToken(jwt), new DateTimeOffset(expires, TimeSpan.Zero));
    }

    public JwkPublicKey GetJwk()
    {
        var p = _publicRsa.ExportParameters(false);
        return new JwkPublicKey("RSA", "sig", KeyId, "RS256", Base64UrlEncoder.Encode(p.Modulus!), Base64UrlEncoder.Encode(p.Exponent!));
    }

    public string NewOpaqueToken() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
    public string HashToken(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    private static string Resolve(string root, string path) => Path.IsPathRooted(path) ? path : Path.Combine(root, path);

    private static string ResolveKeyPath(string root, string? configuredPath, string fallbackRelativePath)
    {
        if (!string.IsNullOrWhiteSpace(configuredPath))
        {
            var resolved = Resolve(root, configuredPath);
            if (File.Exists(resolved)) return resolved;

            var baseResolved = Resolve(AppContext.BaseDirectory, configuredPath);
            if (File.Exists(baseResolved)) return baseResolved;
        }

        var fallbackContent = Resolve(root, fallbackRelativePath);
        if (File.Exists(fallbackContent)) return fallbackContent;

        var fallbackBase = Resolve(AppContext.BaseDirectory, fallbackRelativePath);
        if (File.Exists(fallbackBase)) return fallbackBase;

        return string.IsNullOrWhiteSpace(configuredPath) ? fallbackContent : Resolve(root, configuredPath);
    }

    public void Dispose() { _privateRsa.Dispose(); _publicRsa.Dispose(); }
}
