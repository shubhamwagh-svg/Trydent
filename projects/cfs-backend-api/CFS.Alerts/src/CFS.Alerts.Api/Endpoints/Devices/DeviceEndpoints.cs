using CFS.Alerts.Application.Abstractions;
using CFS.Alerts.Application.Common;
using CFS.Alerts.Application.Devices;
using CFS.Alerts.Application.DTOs;
using FastEndpoints;
using MediatR;

namespace CFS.Alerts.Api.Endpoints.Devices;

// ---------------- GET /api/devices/status ----------------
public sealed class GetDevicesStatusRequest
{
    public string? Type { get; set; }
    public string? Status { get; set; }
    public string? GateOrEquipment { get; set; }
}

public sealed class GetDevicesStatusEndpoint(ISender sender, IRequestContextAccessor ctx)
    : Endpoint<GetDevicesStatusRequest, IReadOnlyList<DeviceStatusDto>>
{
    public override void Configure()
    {
        Get("api/devices/status");
        Policies("devices.view|alerts.view");
        Tags("Devices");
        Summary(s =>
        {
            s.Summary = "Get live status and health of all monitored devices";
            s.Description = "Returns deviceId, name, type, gateOrEquipment, status, health, reading, lastSeenAt, statusChangedAt, reason, and changedBy.";
        });
    }

    public override async Task HandleAsync(GetDevicesStatusRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await sender.Send(new GetDevicesStatusQuery(c.ClientId, c.SiteId, r.Type, r.Status, r.GateOrEquipment), ct);
        await Send.OkAsync(result, ct);
    }
}

// ---------------- GET /api/devices/{id}/status-history ----------------
public sealed class GetDeviceStatusHistoryRequest
{
    public string Id { get; set; } = string.Empty;
    public int Limit { get; set; } = 100;
}

public sealed class GetDeviceStatusHistoryEndpoint(ISender sender, IRequestContextAccessor ctx)
    : Endpoint<GetDeviceStatusHistoryRequest, IReadOnlyList<DeviceStatusHistoryDto>>
{
    public override void Configure()
    {
        Get("api/devices/{id}/status-history");
        Policies("devices.view|alerts.view");
        Tags("Devices");
        Summary(s =>
        {
            s.Summary = "Get full status change history and downtime for a device";
            s.Description = "Returns every status transition with start time, end time, and totalDowntimeSeconds.";
        });
    }

    public override async Task HandleAsync(GetDeviceStatusHistoryRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await sender.Send(new GetDeviceStatusHistoryQuery(c.ClientId, c.SiteId, r.Id, r.Limit), ct);
        await Send.OkAsync(result, ct);
    }
}

// ---------------- GET /api/devices/status-history ----------------
public sealed class ListSiteDeviceStatusHistoryRequest
{
    public DateTimeOffset? From { get; set; }
    public DateTimeOffset? To { get; set; }
    public string? DeviceId { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 25;
    public string? Q { get; set; }
}

public sealed class ListSiteDeviceStatusHistoryEndpoint(ISender sender, IRequestContextAccessor ctx)
    : Endpoint<ListSiteDeviceStatusHistoryRequest, PagedResult<SiteDeviceStatusHistoryReportDto>>
{
    public override void Configure()
    {
        Get("api/devices/status-history");
        Policies("devices.view|alerts.view");
        Tags("Devices");
        Summary(s =>
        {
            s.Summary = "Get site-wide device status transition history for System & Audit reports";
            s.Description = "Returns paged online/offline/degraded/maintenance device transitions, newest first.";
        });
    }

    public override async Task HandleAsync(ListSiteDeviceStatusHistoryRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await sender.Send(
            new ListSiteDeviceStatusHistoryQuery(c.ClientId, c.SiteId, r.From, r.To, r.DeviceId, r.Page, r.PageSize, r.Q),
            ct);
        await Send.OkAsync(result, ct);
    }
}

// ---------------- PUT /api/devices/{id}/maintenance ----------------
public sealed class SetDeviceMaintenanceRequest
{
    public string Id { get; set; } = string.Empty;
    public bool InMaintenance { get; set; } = true;
    public DateTimeOffset? PlannedEndAt { get; set; }
    public string? Reason { get; set; }
}

public sealed class SetDeviceMaintenanceEndpoint(ISender sender, IRequestContextAccessor ctx)
    : Endpoint<SetDeviceMaintenanceRequest, DeviceStatusDto>
{
    public override void Configure()
    {
        Put("api/devices/{id}/maintenance");
        Policies("devices.manage|alerts.manage");
        Tags("Devices");
        Summary(s =>
        {
            s.Summary = "Place a device into or out of planned maintenance";
            s.Description = "Suppresses offline alerts until PlannedEndAt passes; raises DEVICE_MAINTENANCE_OVERDUE if exceeded.";
        });
    }

    public override async Task HandleAsync(SetDeviceMaintenanceRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await sender.Send(new SetDeviceMaintenanceCommand(
            c.ClientId, c.SiteId, r.Id, r.InMaintenance, r.PlannedEndAt, r.Reason, c.UserName), ct);
        await Send.OkAsync(result, ct);
    }
}

// ---------------- POST /api/devices/heartbeat ----------------
public sealed class RecordDeviceHeartbeatRequest
{
    public string DeviceId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Type { get; set; } = "StackerEdgeBox";
    public string GateOrEquipment { get; set; } = string.Empty;
    public string? ReportedStatus { get; set; }
    public string? ReportedHealth { get; set; }
    public DateTimeOffset? DeviceTimestamp { get; set; }
    public double? FrameRateFps { get; set; }
    public bool? CameraBlocked { get; set; }
    public bool? RecorderFailed { get; set; }
    public double? StorageRetentionDays { get; set; }
    public double? StorageUsedPercent { get; set; }
    public double? CpuPercent { get; set; }
    public double? MemoryPercent { get; set; }
    public double? DiskPercent { get; set; }
    public double? TemperatureC { get; set; }
    public string? GpsFixType { get; set; }
    public double? GpsAccuracyMeters { get; set; }
    public bool? SensorReadingBad { get; set; }
    public string? SensorReadingDetail { get; set; }
    public bool? IsPlannedShutdown { get; set; }
    public string? Reason { get; set; }
    public bool HasActiveTaskOnEquipment { get; set; }
}

public sealed class RecordDeviceHeartbeatEndpoint(ISender sender, IRequestContextAccessor ctx)
    : Endpoint<RecordDeviceHeartbeatRequest, DeviceStatusDto>
{
    public override void Configure()
    {
        Post("api/devices/heartbeat");
        Policies("devices.manage|alerts.manage");
        Tags("Devices");
        Summary(s =>
        {
            s.Summary = "Ingest device heartbeat, shutdown signal, or health telemetry";
            s.Description = "Suggested interval: every 30s (offline after 2m). Auto-recovers offline alerts, detects flapping, checks clock drift & health limits, and broadcasts DeviceStatusChanged over SignalR.";
        });
    }

    public override async Task HandleAsync(RecordDeviceHeartbeatRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await sender.Send(new RecordDeviceHeartbeatCommand(
            c.ClientId, c.SiteId, r.DeviceId, r.Name, r.Type, r.GateOrEquipment,
            r.ReportedStatus, r.ReportedHealth, r.DeviceTimestamp,
            r.FrameRateFps, r.CameraBlocked, r.RecorderFailed, r.StorageRetentionDays, r.StorageUsedPercent,
            r.CpuPercent, r.MemoryPercent, r.DiskPercent, r.TemperatureC,
            r.GpsFixType, r.GpsAccuracyMeters, r.SensorReadingBad, r.SensorReadingDetail,
            r.IsPlannedShutdown, r.Reason, c.UserName, r.HasActiveTaskOnEquipment), ct);
        await Send.OkAsync(result, ct);
    }
}
