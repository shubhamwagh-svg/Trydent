using System.Text.Json.Serialization;
using CFS.YardOps.Application.Common;

namespace CFS.YardOps.Api.Endpoints.YardEvents;

public sealed class CreateYardEventRequest
{
    public Guid? Id { get; set; }
    public string? SourceEventId { get; set; }
    public string? TaskId { get; set; }
    public string VisitId { get; set; } = string.Empty;
    public string EventType { get; set; } = string.Empty;
    public string DeviceId { get; set; } = string.Empty;
    public string? MachineId { get; set; }
    public string? EquipmentId { get; set; }
    public DateTimeOffset CapturedAt { get; set; }

    [JsonConverter(typeof(FlexibleTierStringConverter))]
    public string Tier { get; set; } = string.Empty;

    public ContainerReq Container { get; set; } = new();
    public EventReq Event { get; set; } = new();
    public GpsReq Gps { get; set; } = new();
    public List<SensorReq>? Sensors { get; set; }
    public List<ImageReq> Images { get; set; } = [];
}
