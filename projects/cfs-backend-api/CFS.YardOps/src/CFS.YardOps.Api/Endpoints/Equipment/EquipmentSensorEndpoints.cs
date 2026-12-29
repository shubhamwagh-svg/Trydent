using System.Text.Json.Serialization;
using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Equipment.DTOs;
using CFS.YardOps.Application.Equipment.Services;
using FastEndpoints;

namespace CFS.YardOps.Api.Endpoints.Equipment;

public sealed class EquipmentSensorsRouteRequest
{
    public string EquipmentId { get; set; } = string.Empty;
}

public sealed class UpsertEquipmentSensorsEndpointRequest
{
    public string EquipmentId { get; set; } = string.Empty;
    public List<EquipmentSensorInput> Sensors { get; set; } = [];
}

public sealed class RecordEquipmentDeviceEventEndpointRequest
{
    private string _eventId = string.Empty;
    private string? _equipmentId;
    private string _deviceId = string.Empty;

    public string EventId
    {
        get => _eventId;
        set => _eventId = value ?? string.Empty;
    }

    [JsonPropertyName("event_id")]
    public string? EventIdSnake
    {
        get => null;
        set { if (!string.IsNullOrWhiteSpace(value)) _eventId = value; }
    }

    public string? EquipmentId
    {
        get => _equipmentId;
        set => _equipmentId = value;
    }

    [JsonPropertyName("equipment_id")]
    public string? EquipmentIdSnake
    {
        get => null;
        set { if (!string.IsNullOrWhiteSpace(value)) _equipmentId = value; }
    }

    public string DeviceId
    {
        get => _deviceId;
        set => _deviceId = value ?? string.Empty;
    }

    [JsonPropertyName("device_id")]
    public string? DeviceIdSnake
    {
        get => null;
        set { if (!string.IsNullOrWhiteSpace(value)) _deviceId = value; }
    }

    public int? TotalSensors { get; set; }

    [JsonPropertyName("total_sensors")]
    public int? TotalSensorsSnake
    {
        get => null;
        set { if (value.HasValue) TotalSensors = value; }
    }

    public int? SensorsOn { get; set; }

    [JsonPropertyName("sensors_on")]
    public int? SensorsOnSnake
    {
        get => null;
        set { if (value.HasValue) SensorsOn = value; }
    }

    public int? SensorsOff { get; set; }

    [JsonPropertyName("sensors_off")]
    public int? SensorsOffSnake
    {
        get => null;
        set { if (value.HasValue) SensorsOff = value; }
    }

    public List<EquipmentDeviceSensorEventInput> Sensors { get; set; } = [];
    public DateTimeOffset? Timestamp { get; set; }
}

public sealed class GetEquipmentDeviceEventsEndpointRequest
{
    public string? EquipmentId { get; set; }
    public string? DeviceId { get; set; }
    public string? Type { get; set; }
    public string? Status { get; set; }
    public string? SensorType { get; set; }
}

public sealed class GetEquipmentDeviceEventHistoryEndpointRequest
{
    public string? EquipmentId { get; set; }
    public string? DeviceId { get; set; }
    public int Count { get; set; } = 50;
}

public sealed class GetEquipmentSensorsEndpoint(
    IEquipmentSensorService service,
    IRequestContextAccessor ctx)
    : Endpoint<EquipmentSensorsRouteRequest, IReadOnlyList<EquipmentSensorDto>>
{
    public override void Configure()
    {
        Get("api/equipment/{equipmentId}/sensors");
        Policies("equipment-inspection.view|tasks.view");
        Tags("Equipment");
        Summary(s =>
        {
            s.Summary = "List registered sensors and live health for an equipment unit";
            s.Description = "Returns registered sensors scoped to the authenticated site with heartbeat-timeout evaluation.";
        });
    }

    public override async Task HandleAsync(EquipmentSensorsRouteRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await service.GetEquipmentSensorsAsync(c.ClientId, c.SiteId, r.EquipmentId, ct);
        await Send.OkAsync(result, ct);
    }
}

public sealed class UpsertEquipmentSensorsEndpoint(
    IEquipmentSensorService service,
    IRequestContextAccessor ctx)
    : Endpoint<UpsertEquipmentSensorsEndpointRequest, IReadOnlyList<EquipmentSensorDto>>
{
    public override void Configure()
    {
        Put("api/equipment/{equipmentId}/sensors");
        Policies("equipment-inspection.manage|tasks.manage");
        Tags("Equipment");
        Summary(s =>
        {
            s.Summary = "Register or update sensors attached to an equipment unit";
            s.Description = "Upserts expected hardware sensors for the equipment unit within the authenticated site.";
        });
    }

    public override async Task HandleAsync(UpsertEquipmentSensorsEndpointRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await service.UpsertSensorsAsync(
            c.ClientId,
            c.SiteId,
            r.EquipmentId,
            new UpsertEquipmentSensorsRequest { Sensors = r.Sensors ?? [] },
            c.UserId.ToString(),
            ct);
        await Send.OkAsync(result, ct);
    }
}

public sealed class RecordEquipmentDeviceEventEndpoint(
    IEquipmentSensorService service,
    IRequestContextAccessor ctx)
    : Endpoint<RecordEquipmentDeviceEventEndpointRequest, EquipmentDeviceEventDto>
{
    public override void Configure()
    {
        Post("api/equipment/devices/events");
        Policies("equipment-inspection.manage|tasks.manage|yard-events.manage");
        Tags("Equipment");
        Summary(s =>
        {
            s.Summary = "Ingest yard equipment edge/sensor health status event";
            s.Description = "Tenant- and site-scoped idempotent ingestion for yard equipment heartbeats and sensor status transitions.";
        });
    }

    public override async Task HandleAsync(RecordEquipmentDeviceEventEndpointRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var cmd = new RecordEquipmentDeviceEventCommand(
            r.EventId,
            r.EquipmentId,
            r.DeviceId,
            r.TotalSensors,
            r.SensorsOn,
            r.SensorsOff,
            r.Sensors ?? [],
            r.Timestamp);
        var result = await service.RecordDeviceEventAsync(c.ClientId, c.SiteId, cmd, ct);
        await Send.OkAsync(result, ct);
    }
}

public sealed class GetEquipmentDeviceEventsEndpoint(
    IEquipmentSensorService service,
    IRequestContextAccessor ctx)
    : Endpoint<GetEquipmentDeviceEventsEndpointRequest, EquipmentDeviceEventsResponse>
{
    public override void Configure()
    {
        Get("api/equipment/devices/events");
        Policies("equipment-inspection.view|tasks.view");
        Tags("Equipment");
        Summary(s =>
        {
            s.Summary = "Get latest yard equipment and sensor health snapshot";
            s.Description = "Returns equipment grouped with their registered sensors and live online/degraded/offline status for the authenticated site.";
        });
    }

    public override async Task HandleAsync(GetEquipmentDeviceEventsEndpointRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await service.GetLatestDeviceEventsAsync(
            c.ClientId,
            c.SiteId,
            new EquipmentDeviceEventsQuery(r.EquipmentId, r.DeviceId, r.Type, r.Status, r.SensorType),
            ct);
        await Send.OkAsync(result, ct);
    }
}

public sealed class GetEquipmentDeviceEventHistoryEndpoint(
    IEquipmentSensorService service,
    IRequestContextAccessor ctx)
    : Endpoint<GetEquipmentDeviceEventHistoryEndpointRequest, EquipmentDeviceEventHistoryResponse>
{
    public override void Configure()
    {
        Get("api/equipment/devices/events/history");
        Policies("equipment-inspection.view|tasks.view");
        Tags("Equipment");
        Summary(s =>
        {
            s.Summary = "Get recent equipment sensor status transition events";
            s.Description = "Returns recent status-change snapshots recorded for registered yard equipment in the authenticated site.";
        });
    }

    public override async Task HandleAsync(GetEquipmentDeviceEventHistoryEndpointRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await service.GetDeviceEventHistoryAsync(c.ClientId, c.SiteId, r.EquipmentId, r.DeviceId, r.Count, ct);
        await Send.OkAsync(result, ct);
    }
}
