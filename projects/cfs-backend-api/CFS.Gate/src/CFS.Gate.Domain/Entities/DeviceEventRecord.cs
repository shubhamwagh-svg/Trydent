using CFS.Gate.Domain.Exceptions;

namespace CFS.Gate.Domain.Entities;

public sealed class DeviceEventRecord
{
    private DeviceEventRecord() { }

    public Guid Id { get; private set; }
    public Guid ClientId { get; private set; }
    public Guid SiteId { get; private set; }
    public string EventId { get; private set; } = null!;
    public string DeviceId { get; private set; } = null!;
    public string Location { get; private set; } = null!;
    public int TotalCameras { get; private set; }
    public int CamerasOn { get; private set; }
    public int CamerasOff { get; private set; }
    public string CamerasJson { get; private set; } = "[]";
    public DateTimeOffset Timestamp { get; private set; }
    public DateTimeOffset ReceivedAt { get; private set; }

    public static DeviceEventRecord Create(
        Guid clientId,
        Guid siteId,
        string eventId,
        string deviceId,
        string location,
        int totalCameras,
        int camerasOn,
        int camerasOff,
        string camerasJson,
        DateTimeOffset timestamp,
        DateTimeOffset receivedAt)
    {
        if (clientId == Guid.Empty) throw new DomainRuleException("Client is required.");
        if (siteId == Guid.Empty) throw new DomainRuleException("Site is required.");
        if (string.IsNullOrWhiteSpace(eventId)) throw new DomainRuleException("EventId is required.");
        if (string.IsNullOrWhiteSpace(deviceId)) throw new DomainRuleException("DeviceId is required.");
        if (string.IsNullOrWhiteSpace(location)) throw new DomainRuleException("Location is required.");
        if (totalCameras < 0 || camerasOn < 0 || camerasOff < 0)
            throw new DomainRuleException("Camera counts cannot be negative.");

        return new DeviceEventRecord
        {
            Id = Guid.NewGuid(),
            ClientId = clientId,
            SiteId = siteId,
            EventId = eventId.Trim(),
            DeviceId = deviceId.Trim(),
            Location = location.Trim().ToUpperInvariant(),
            TotalCameras = totalCameras,
            CamerasOn = camerasOn,
            CamerasOff = camerasOff,
            CamerasJson = string.IsNullOrWhiteSpace(camerasJson) ? "[]" : camerasJson,
            Timestamp = timestamp.ToUniversalTime(),
            ReceivedAt = receivedAt.ToUniversalTime()
        };
    }
}
