namespace CFS.Integration.Api.Authentication;
public sealed class JwtOptions
{
    public const string Section = "Jwt";
    public string Issuer { get; init; } = string.Empty;
    public string Audience { get; init; } = string.Empty;
    public string PublicKeyPath { get; init; } = string.Empty;
}
