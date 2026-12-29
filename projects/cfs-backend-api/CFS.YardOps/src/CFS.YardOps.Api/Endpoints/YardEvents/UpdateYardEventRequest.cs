using System.Text.Json.Serialization;
using CFS.YardOps.Application.Common;

namespace CFS.YardOps.Api.Endpoints.YardEvents;

public sealed class UpdateYardEventRequest
{
    public Guid? Id { get; set; }
    public string? SourceEventId { get; set; }
    public string? TaskId { get; set; }
    public string? VisitId { get; set; }
    public string? EventType { get; set; }
    public string? DeviceId { get; set; }
    public string? MachineId { get; set; }
    public string? EquipmentId { get; set; }
    public DateTimeOffset? CapturedAt { get; set; }

    [JsonConverter(typeof(FlexibleTierStringConverter))]
    public string? Tier { get; set; }

    public ContainerReq? Container { get; set; }
    public EventReq? Event { get; set; }
    public GpsReq? Gps { get; set; }
    public List<SensorReq>? Sensors { get; set; }
    public List<ImageReq>? Images { get; set; }
}
