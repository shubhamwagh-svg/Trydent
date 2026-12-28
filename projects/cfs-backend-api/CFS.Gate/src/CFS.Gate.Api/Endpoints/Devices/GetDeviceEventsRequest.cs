using CFS.Gate.Api.Endpoints.Common;

namespace CFS.Gate.Api.Endpoints.Devices;

public sealed class GetDeviceEventsRequest : TenantScopedRequest
{
    public string? DeviceId { get; set; }
    public string? Location { get; set; }
    public string? EventId { get; set; }
    public DateTimeOffset? From { get; set; }
    public DateTimeOffset? To { get; set; }
}
