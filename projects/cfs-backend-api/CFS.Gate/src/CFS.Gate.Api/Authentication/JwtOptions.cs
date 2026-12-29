namespace CFS.Gate.Api.Authentication;

public sealed class JwtOptions
{
    public const string Section = "Jwt";

    public string Issuer { get; init; } = string.Empty;
    public string Audience { get; init; } = string.Empty;
    public int ClockSkewSeconds { get; init; } = 30;

    // Production/rotation-ready configuration. Add both old and new public keys
    // during a rotation window. KeyId must match the JWT 'kid' emitted by CFS.Admin.
    public JwtPublicKeyOptions[] Keys { get; init; } = [];

    // Backward-compatible single-key settings. Prefer Keys for production.
    public string? KeyId { get; init; }
    public string PublicKeyPath { get; init; } = string.Empty;
    public string PublicKeyPem { get; init; } = string.Empty;
}
