using CFS.Admin.Domain;

namespace CFS.Admin.Application.Abstractions;

public interface ITokenService
{
    AccessTokenValue CreateAccessToken(
        User user,
        Guid? clientId,
        Guid? siteId,
        IEnumerable<string> roles,
        UserAccessSnapshot? access = null);
    string NewOpaqueToken();
    string HashToken(string token);
    JwkPublicKey GetJwk();
}
