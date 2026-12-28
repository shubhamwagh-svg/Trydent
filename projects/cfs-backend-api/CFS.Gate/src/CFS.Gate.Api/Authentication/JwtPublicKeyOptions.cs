namespace CFS.Gate.Api.Authentication;

public sealed class JwtPublicKeyOptions
{
    public string KeyId { get; init; } = string.Empty;
    public string PublicKeyPath { get; init; } = string.Empty;
    public string PublicKeyPem { get; init; } = string.Empty;
}
