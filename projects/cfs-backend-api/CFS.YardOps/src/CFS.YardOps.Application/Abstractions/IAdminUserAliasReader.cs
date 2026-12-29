namespace CFS.YardOps.Application.Abstractions;

public interface IAdminUserAliasReader
{
    Task<IReadOnlyList<string>> GetUserAliasesAsync(
        Guid userId,
        IReadOnlyCollection<string> knownAliases,
        CancellationToken ct = default);
}

public sealed class NullAdminUserAliasReader : IAdminUserAliasReader
{
    public static readonly NullAdminUserAliasReader Instance = new();

    public Task<IReadOnlyList<string>> GetUserAliasesAsync(
        Guid userId,
        IReadOnlyCollection<string> knownAliases,
        CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<string>>([]);
}
