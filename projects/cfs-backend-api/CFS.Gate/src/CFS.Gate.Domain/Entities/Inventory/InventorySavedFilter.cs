using CFS.Gate.Domain.Exceptions;

namespace CFS.Gate.Domain.Entities.Inventory;

public sealed class InventorySavedFilter
{
    private InventorySavedFilter() { }

    public Guid Id { get; private set; }
    public Guid ClientId { get; private set; }
    public Guid SiteId { get; private set; }
    public Guid UserId { get; private set; }
    public string Name { get; private set; } = null!;
    public bool IsDefault { get; private set; }
    public string? Search { get; private set; }
    public string? QuickJson { get; private set; }
    public string? AdvancedJson { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public static InventorySavedFilter Create(
        Guid clientId,
        Guid siteId,
        Guid userId,
        string name,
        bool isDefault,
        string? search,
        string? quickJson,
        string? advancedJson,
        DateTimeOffset now)
    {
        if (clientId == Guid.Empty) throw new DomainRuleException("Client is required.");
        if (siteId == Guid.Empty) throw new DomainRuleException("Site is required.");
        if (userId == Guid.Empty) throw new DomainRuleException("User is required.");
        if (string.IsNullOrWhiteSpace(name)) throw new DomainRuleException("Filter name is required.");

        return new InventorySavedFilter
        {
            Id = Guid.NewGuid(),
            ClientId = clientId,
            SiteId = siteId,
            UserId = userId,
            Name = name.Trim(),
            IsDefault = isDefault,
            Search = search?.Trim(),
            QuickJson = quickJson,
            AdvancedJson = advancedJson,
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    public void Update(string name, bool isDefault, string? search, string? quickJson, string? advancedJson, DateTimeOffset now)
    {
        Name = name.Trim();
        IsDefault = isDefault;
        Search = search?.Trim();
        QuickJson = quickJson;
        AdvancedJson = advancedJson;
        UpdatedAt = now;
    }
}

