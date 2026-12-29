namespace CFS.Integration.Infrastructure.Configuration;
public sealed class KeyVaultOptions
{
    public const string Section = "KeyVault";
    public string? VaultUri { get; init; }
}
