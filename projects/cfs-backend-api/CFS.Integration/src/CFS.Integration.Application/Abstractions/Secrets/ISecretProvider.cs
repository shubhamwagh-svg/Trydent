namespace CFS.Integration.Application.Abstractions.Secrets;
public interface ISecretProvider
{
    Task<string?> GetSecretAsync(string name, CancellationToken ct);
}
