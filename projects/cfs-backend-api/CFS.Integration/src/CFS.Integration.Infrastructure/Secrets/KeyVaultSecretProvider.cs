using Azure.Security.KeyVault.Secrets;
using CFS.Integration.Application.Abstractions.Secrets;

namespace CFS.Integration.Infrastructure.Secrets;

public sealed class KeyVaultSecretProvider(SecretClient client) : ISecretProvider
{
    public async Task<string?> GetSecretAsync(string name, CancellationToken ct)
    {
        var response = await client.GetSecretAsync(name, cancellationToken: ct);
        return response.Value.Value;
    }
}
