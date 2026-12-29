using CFS.Integration.Application.Abstractions.Secrets;
using Microsoft.Extensions.Configuration;

namespace CFS.Integration.Infrastructure.Secrets;

public sealed class ConfigurationSecretProvider(IConfiguration configuration) : ISecretProvider
{
    public Task<string?> GetSecretAsync(string name, CancellationToken ct) =>
        Task.FromResult(configuration[$"IntegrationSecrets:{name}"]);
}
