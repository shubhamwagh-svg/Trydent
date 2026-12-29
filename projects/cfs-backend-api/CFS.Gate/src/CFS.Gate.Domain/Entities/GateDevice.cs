using CFS.Gate.Domain.Exceptions;

namespace CFS.Gate.Domain.Entities;

public sealed class GateDevice
{
    private GateDevice() { }

    public Guid Id { get; private set; }
    public Guid ClientId { get; private set; }
    public Guid SiteId { get; private set; }
    public string DeviceId { get; private set; } = null!;
    public string Name { get; private set; } = null!;
    public bool IsActive { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public static GateDevice Create(Guid clientId, Guid siteId, string deviceId, string name, DateTimeOffset now)
    {
        if (clientId == Guid.Empty || siteId == Guid.Empty)
            throw new DomainRuleException("Client and site are required for a gate device.");
        if (string.IsNullOrWhiteSpace(deviceId))
            throw new DomainRuleException("DeviceId is required.");
        if (string.IsNullOrWhiteSpace(name))
            throw new DomainRuleException("Device name is required.");

        return new GateDevice
        {
            Id = Guid.NewGuid(),
            ClientId = clientId,
            SiteId = siteId,
            DeviceId = deviceId.Trim(),
            Name = name.Trim(),
            IsActive = true,
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    public void Update(string name, bool isActive, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new DomainRuleException("Device name is required.");
        Name = name.Trim();
        IsActive = isActive;
        UpdatedAt = now;
    }
}
