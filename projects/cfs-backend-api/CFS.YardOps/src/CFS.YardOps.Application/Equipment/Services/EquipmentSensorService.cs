using System.Text.Json;
using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Common;
using CFS.YardOps.Application.Equipment.DTOs;
using CFS.YardOps.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CFS.YardOps.Application.Equipment.Services;

public sealed class EquipmentSensorService(
    IYardOpsDbContext db,
    ITaskEventNotifier? taskNotifier = null,
    ILogger<EquipmentSensorService>? logger = null) : IEquipmentSensorService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public async Task<IReadOnlyList<EquipmentSensorDto>> GetEquipmentSensorsAsync(
        Guid clientId,
        Guid siteId,
        string equipmentId,
        CancellationToken ct)
    {
        var (equipment, device) = await ResolveEquipmentAndDeviceAsync(clientId, siteId, equipmentId, null, createDeviceIfMissing: false, ct);
        var now = DateTimeOffset.UtcNow;
        var timeout = device?.HeartbeatTimeoutSeconds ?? EquipmentHealthHelper.DefaultHeartbeatTimeoutSeconds;

        var sensors = await db.EquipmentSensors.AsNoTracking()
            .Where(s => s.EquipmentPk == equipment.Id)
            .OrderBy(s => s.SensorName)
            .ThenBy(s => s.SensorId)
            .ToListAsync(ct);

        return sensors
            .Select(s => EquipmentHealthHelper.MapSensorDto(s, timeout, now))
            .ToList();
    }

    public async Task<IReadOnlyList<EquipmentSensorDto>> UpsertSensorsAsync(
        Guid clientId,
        Guid siteId,
        string equipmentId,
        UpsertEquipmentSensorsRequest request,
        string performedBy,
        CancellationToken ct)
    {
        if (request?.Sensors is null)
        {
            throw new BadRequestException("Sensors payload is required.");
        }

        var (equipment, device) = await ResolveEquipmentAndDeviceAsync(clientId, siteId, equipmentId, null, createDeviceIfMissing: true, ct);
        var now = DateTimeOffset.UtcNow;
        var effectiveSiteId = equipment.SiteId != Guid.Empty ? equipment.SiteId : siteId;
        var timeout = device?.HeartbeatTimeoutSeconds ?? EquipmentHealthHelper.DefaultHeartbeatTimeoutSeconds;

        var existingSensors = await db.EquipmentSensors
            .Where(s => s.EquipmentPk == equipment.Id)
            .ToListAsync(ct);
        var bySensorId = existingSensors.ToDictionary(s => s.SensorId, StringComparer.OrdinalIgnoreCase);

        foreach (var input in request.Sensors)
        {
            var sensorId = (input.SensorId ?? string.Empty).Trim().ToUpperInvariant();
            if (string.IsNullOrWhiteSpace(sensorId))
            {
                throw new BadRequestException("SensorId is required for every registered sensor.");
            }

            var sensorType = string.IsNullOrWhiteSpace(input.SensorType)
                ? "SENSOR"
                : input.SensorType.Trim().ToUpperInvariant();
            var sensorName = string.IsNullOrWhiteSpace(input.SensorName)
                ? sensorId
                : input.SensorName.Trim();
            var ipOrAddress = string.IsNullOrWhiteSpace(input.IpOrAddress)
                ? null
                : input.IpOrAddress.Trim();

            if (bySensorId.TryGetValue(sensorId, out var existing))
            {
                existing.SensorType = sensorType;
                existing.SensorName = sensorName;
                existing.IpOrAddress = ipOrAddress;
                existing.Enabled = input.Enabled;
                existing.IsCritical = input.IsCritical;
                if (!input.Enabled && existing.Status != "DISABLED")
                {
                    existing.Status = "DISABLED";
                    existing.LastStatusChangeAt = now;
                }
                else if (input.Enabled && existing.Status == "DISABLED")
                {
                    existing.Status = "UNKNOWN";
                    existing.LastStatusChangeAt = now;
                }
                existing.UpdatedAt = now;
            }
            else
            {
                var created = new YardEquipmentSensor
                {
                    ClientId = equipment.ClientId,
                    SiteId = effectiveSiteId,
                    EquipmentPk = equipment.Id,
                    EquipmentId = equipment.EquipmentId,
                    SensorId = sensorId,
                    SensorType = sensorType,
                    SensorName = sensorName,
                    IpOrAddress = ipOrAddress,
                    Enabled = input.Enabled,
                    IsCritical = input.IsCritical,
                    Status = input.Enabled ? "UNKNOWN" : "DISABLED",
                    CreatedAt = now,
                    UpdatedAt = now
                };
                await db.EquipmentSensors.AddAsync(created, ct);
                existingSensors.Add(created);
                bySensorId[sensorId] = created;
            }
        }

        await db.AuditLogs.AddAsync(new TaskAuditLog
        {
            ClientId = equipment.ClientId,
            SiteId = effectiveSiteId,
            Entity = "equipment_sensor",
            Action = "UPSERT_SENSORS",
            Details = $"Registered/updated {request.Sensors.Count} sensor(s) for equipment {equipment.EquipmentId}",
            PerformedBy = string.IsNullOrWhiteSpace(performedBy) ? "system" : performedBy,
            PerformedAt = now
        }, ct);

        await db.SaveChangesAsync(ct);

        return existingSensors
            .OrderBy(s => s.SensorName)
            .ThenBy(s => s.SensorId)
            .Select(s => EquipmentHealthHelper.MapSensorDto(s, timeout, now))
            .ToList();
    }

    public async Task<EquipmentDeviceEventDto> RecordDeviceEventAsync(
        Guid clientId,
        Guid siteId,
        RecordEquipmentDeviceEventCommand command,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(command.EventId))
        {
            throw new BadRequestException("EventId is required.");
        }

        var normalizedEventId = command.EventId.Trim();
        var normalizedDeviceId = (command.DeviceId ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(command.EquipmentId) && string.IsNullOrWhiteSpace(normalizedDeviceId))
        {
            throw new BadRequestException("Either EquipmentId or DeviceId is required.");
        }

        var (equipment, device) = await ResolveEquipmentAndDeviceAsync(
            clientId,
            siteId,
            command.EquipmentId,
            normalizedDeviceId,
            createDeviceIfMissing: true,
            ct);

        if (!(device?.IsActive ?? true) || string.Equals(equipment.Status, "Inactive", StringComparison.OrdinalIgnoreCase))
        {
            throw new ForbiddenException($"Equipment '{equipment.EquipmentId}' is not active.");
        }

        var effectiveSiteId = equipment.SiteId != Guid.Empty ? equipment.SiteId : siteId;
        var existingEvent = await db.EquipmentSensorEvents.AsNoTracking()
            .FirstOrDefaultAsync(x => x.ClientId == equipment.ClientId
                                   && x.SiteId == effectiveSiteId
                                   && x.EventId == normalizedEventId, ct);
        if (existingEvent is not null)
        {
            return MapStoredEvent(existingEvent, device?.ConnectivityStatus ?? "UNKNOWN");
        }

        var now = DateTimeOffset.UtcNow;
        var eventTs = (command.Timestamp.HasValue && command.Timestamp.Value != default)
            ? command.Timestamp.Value.ToUniversalTime()
            : now;

        var incomingSensors = command.Sensors ?? [];
        var equipmentSensors = await db.EquipmentSensors
            .Where(s => s.EquipmentPk == equipment.Id)
            .ToListAsync(ct);
        var bySensorId = equipmentSensors.ToDictionary(s => s.SensorId, StringComparer.OrdinalIgnoreCase);

        var anySensorChanged = false;
        foreach (var rawSensor in incomingSensors)
        {
            var sensorId = (rawSensor.SensorId ?? string.Empty).Trim().ToUpperInvariant();
            if (string.IsNullOrWhiteSpace(sensorId))
            {
                continue;
            }

            var normStatus = EquipmentHealthHelper.NormalizeSensorStatus(rawSensor.Status, rawSensor.Enabled);
            var sensorHeartbeat = (rawSensor.LastHeartbeatAt ?? eventTs).ToUniversalTime();
            var metricsJson = rawSensor.Metrics is { Count: > 0 }
                ? JsonSerializer.Serialize(rawSensor.Metrics, JsonOptions)
                : null;
            var reason = string.IsNullOrWhiteSpace(rawSensor.StatusReason)
                ? null
                : rawSensor.StatusReason.Trim();

            if (bySensorId.TryGetValue(sensorId, out var existing))
            {
                if (!string.Equals(existing.Status, normStatus, StringComparison.Ordinal) || existing.Enabled != rawSensor.Enabled)
                {
                    anySensorChanged = true;
                    existing.LastStatusChangeAt = rawSensor.LastStatusChangeAt?.ToUniversalTime() ?? now;
                }

                if (!string.IsNullOrWhiteSpace(rawSensor.SensorType))
                    existing.SensorType = rawSensor.SensorType.Trim().ToUpperInvariant();
                if (!string.IsNullOrWhiteSpace(rawSensor.SensorName))
                    existing.SensorName = rawSensor.SensorName.Trim();
                if (!string.IsNullOrWhiteSpace(rawSensor.IpOrAddress))
                    existing.IpOrAddress = rawSensor.IpOrAddress.Trim();

                existing.Enabled = rawSensor.Enabled;
                existing.Status = normStatus;
                existing.StatusReason = reason;
                if (metricsJson is not null)
                    existing.MetricsJson = metricsJson;
                existing.LastHeartbeatAt = sensorHeartbeat;
                if (normStatus == "ONLINE")
                    existing.LastSuccessfulCheck = rawSensor.LastSuccessfulCheck?.ToUniversalTime() ?? sensorHeartbeat;
                existing.UpdatedAt = now;
            }
            else
            {
                anySensorChanged = true;
                var created = new YardEquipmentSensor
                {
                    ClientId = equipment.ClientId,
                    SiteId = effectiveSiteId,
                    EquipmentPk = equipment.Id,
                    EquipmentId = equipment.EquipmentId,
                    SensorId = sensorId,
                    SensorType = string.IsNullOrWhiteSpace(rawSensor.SensorType) ? "SENSOR" : rawSensor.SensorType.Trim().ToUpperInvariant(),
                    SensorName = string.IsNullOrWhiteSpace(rawSensor.SensorName) ? sensorId : rawSensor.SensorName.Trim(),
                    IpOrAddress = string.IsNullOrWhiteSpace(rawSensor.IpOrAddress) ? null : rawSensor.IpOrAddress.Trim(),
                    Enabled = rawSensor.Enabled,
                    Status = normStatus,
                    StatusReason = reason,
                    MetricsJson = metricsJson,
                    LastSuccessfulCheck = normStatus == "ONLINE"
                        ? (rawSensor.LastSuccessfulCheck?.ToUniversalTime() ?? sensorHeartbeat)
                        : rawSensor.LastSuccessfulCheck?.ToUniversalTime(),
                    LastStatusChangeAt = rawSensor.LastStatusChangeAt?.ToUniversalTime() ?? now,
                    LastHeartbeatAt = sensorHeartbeat,
                    CreatedAt = now,
                    UpdatedAt = now
                };
                await db.EquipmentSensors.AddAsync(created, ct);
                equipmentSensors.Add(created);
                bySensorId[sensorId] = created;
            }
        }

        var prevConnectivity = device!.ConnectivityStatus;
        device.LastHeartbeatAt = eventTs > now ? now : eventTs;
        if (!string.IsNullOrWhiteSpace(normalizedDeviceId) && string.IsNullOrWhiteSpace(device.EdgeDeviceId))
        {
            device.EdgeDeviceId = normalizedDeviceId;
        }

        var (newConnectivity, totalSensors, sensorsOn, sensorsOff) =
            EquipmentHealthHelper.ComputeEquipmentConnectivity(device, equipmentSensors, now);
        device.ConnectivityStatus = newConnectivity;
        device.UpdatedAt = now;

        var effectiveTotal = command.TotalSensors ?? totalSensors;
        var effectiveOn = command.SensorsOn ?? sensorsOn;
        var effectiveOff = command.SensorsOff ?? sensorsOff;

        var latestStoredEvent = await db.EquipmentSensorEvents.AsNoTracking()
            .Where(x => x.ClientId == equipment.ClientId
                     && x.SiteId == effectiveSiteId
                     && x.EquipmentId == equipment.EquipmentId)
            .OrderByDescending(x => x.EventTimestamp)
            .ThenByDescending(x => x.ReceivedAt)
            .FirstOrDefaultAsync(ct);

        var sensorDtos = equipmentSensors
            .OrderBy(s => s.SensorName)
            .ThenBy(s => s.SensorId)
            .Select(s => EquipmentHealthHelper.MapSensorDto(s, device.HeartbeatTimeoutSeconds, now))
            .ToList();

        var shouldAppendEvent = latestStoredEvent is null
            || anySensorChanged
            || !string.Equals(prevConnectivity, newConnectivity, StringComparison.Ordinal)
            || latestStoredEvent.TotalSensors != effectiveTotal
            || latestStoredEvent.SensorsOn != effectiveOn
            || latestStoredEvent.SensorsOff != effectiveOff;

        YardEquipmentSensorEvent eventToReturn;
        if (shouldAppendEvent)
        {
            var stored = new YardEquipmentSensorEvent
            {
                ClientId = equipment.ClientId,
                SiteId = effectiveSiteId,
                EventId = normalizedEventId,
                EquipmentId = equipment.EquipmentId,
                DeviceId = !string.IsNullOrWhiteSpace(normalizedDeviceId)
                    ? normalizedDeviceId
                    : (device.EdgeDeviceId ?? equipment.EquipmentId),
                TotalSensors = effectiveTotal,
                SensorsOn = effectiveOn,
                SensorsOff = effectiveOff,
                SensorsJson = JsonSerializer.Serialize(sensorDtos, JsonOptions),
                EventTimestamp = eventTs,
                ReceivedAt = now
            };
            await db.EquipmentSensorEvents.AddAsync(stored, ct);
            eventToReturn = stored;
        }
        else
        {
            eventToReturn = latestStoredEvent!;
        }

        await db.SaveChangesAsync(ct);

        if (shouldAppendEvent && taskNotifier is not null)
        {
            await SafeNotifyHealthAsync(new EquipmentHealthNotificationDto(
                equipment.ClientId,
                effectiveSiteId,
                equipment.EquipmentId,
                device.EdgeDeviceId,
                newConnectivity,
                totalSensors,
                sensorsOn,
                sensorsOff,
                now,
                Trigger: "DEVICE_EVENT"), ct);
        }

        return new EquipmentDeviceEventDto(
            eventToReturn.Id,
            eventToReturn.EventId,
            eventToReturn.EquipmentId,
            eventToReturn.DeviceId,
            newConnectivity,
            eventToReturn.TotalSensors,
            eventToReturn.SensorsOn,
            eventToReturn.SensorsOff,
            sensorDtos,
            eventToReturn.EventTimestamp,
            eventToReturn.ReceivedAt);
    }

    public async Task<EquipmentDeviceEventsResponse> GetLatestDeviceEventsAsync(
        Guid clientId,
        Guid siteId,
        EquipmentDeviceEventsQuery query,
        CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;

        var eqQuery = db.Equipment.AsNoTracking();
        if (clientId != Guid.Empty)
            eqQuery = eqQuery.Where(x => x.ClientId == clientId);
        if (siteId != Guid.Empty)
            eqQuery = eqQuery.Where(x => x.SiteId == siteId || x.SiteId == Guid.Empty);
        if (!string.IsNullOrWhiteSpace(query.EquipmentId))
        {
            var normEq = query.EquipmentId.Trim().ToUpperInvariant();
            eqQuery = eqQuery.Where(x => x.EquipmentId == normEq);
        }
        if (!string.IsNullOrWhiteSpace(query.Type))
        {
            var typeFilter = query.Type.Trim();
            eqQuery = eqQuery.Where(x => x.Type == typeFilter);
        }

        var equipments = await eqQuery.OrderBy(x => x.EquipmentId).ToListAsync(ct);
        if (equipments.Count == 0)
        {
            return new EquipmentDeviceEventsResponse(
                new EquipmentDeviceStatusSummaryDto(0, 0, 0, 0, 0, 0, 0, 0),
                []);
        }

        var eqPks = equipments.Select(x => x.Id).ToHashSet();
        var eqIds = equipments.Select(x => x.EquipmentId).ToHashSet(StringComparer.OrdinalIgnoreCase);

        var devicesByEqPk = (await db.EquipmentDevices.AsNoTracking()
                .Where(d => eqPks.Contains(d.EquipmentPk))
                .ToListAsync(ct))
            .GroupBy(d => d.EquipmentPk)
            .ToDictionary(g => g.Key, g => g.First());

        var allSensors = await db.EquipmentSensors.AsNoTracking()
            .Where(s => eqPks.Contains(s.EquipmentPk))
            .OrderBy(s => s.SensorName)
            .ThenBy(s => s.SensorId)
            .ToListAsync(ct);
        var sensorsByEqPk = allSensors.GroupBy(s => s.EquipmentPk).ToDictionary(g => g.Key, g => g.ToList());

        var latestEvents = await db.EquipmentSensorEvents.AsNoTracking()
            .Where(e => (clientId == Guid.Empty || e.ClientId == clientId)
                     && (siteId == Guid.Empty || e.SiteId == siteId)
                     && eqIds.Contains(e.EquipmentId))
            .OrderByDescending(e => e.EventTimestamp)
            .ThenByDescending(e => e.ReceivedAt)
            .ToListAsync(ct);
        var latestByEquipment = latestEvents
            .GroupBy(e => e.EquipmentId, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var deviceFilter = string.IsNullOrWhiteSpace(query.DeviceId) ? null : query.DeviceId.Trim();
        var statusFilter = string.IsNullOrWhiteSpace(query.Status) ? null : query.Status.Trim().ToUpperInvariant();
        var sensorTypeFilter = string.IsNullOrWhiteSpace(query.SensorType) ? null : query.SensorType.Trim().ToUpperInvariant();

        var items = new List<EquipmentDeviceStatusItemDto>(equipments.Count);
        int onlineEq = 0, degradedEq = 0, offlineEq = 0, unknownEq = 0;
        int totalSensorsSum = 0, totalOnlineSum = 0, totalOfflineSum = 0;

        foreach (var eq in equipments)
        {
            devicesByEqPk.TryGetValue(eq.Id, out var device);
            if (deviceFilter is not null &&
                !string.Equals(device?.EdgeDeviceId, deviceFilter, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var rawSensors = sensorsByEqPk.TryGetValue(eq.Id, out var list) ? list : [];
            var timeout = device?.HeartbeatTimeoutSeconds ?? EquipmentHealthHelper.DefaultHeartbeatTimeoutSeconds;
            var (connectivity, totalSensors, sensorsOnline, sensorsOffline) =
                EquipmentHealthHelper.ComputeEquipmentConnectivity(device, rawSensors, now);

            if (statusFilter is not null && !string.Equals(connectivity, statusFilter, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var mappedSensors = rawSensors
                .Where(s => sensorTypeFilter is null || string.Equals(s.SensorType, sensorTypeFilter, StringComparison.OrdinalIgnoreCase))
                .Select(s => EquipmentHealthHelper.MapSensorDto(s, timeout, now))
                .ToList();

            if (sensorTypeFilter is not null && mappedSensors.Count == 0)
            {
                continue;
            }

            latestByEquipment.TryGetValue(eq.EquipmentId, out var latestEv);

            items.Add(new EquipmentDeviceStatusItemDto(
                eq.EquipmentId,
                eq.Type,
                eq.MakeModel,
                eq.Status,
                device?.IsActive ?? true,
                device?.EdgeDeviceId,
                connectivity,
                device?.LastHeartbeatAt,
                timeout,
                totalSensors,
                sensorsOnline,
                sensorsOffline,
                latestEv?.EventId,
                latestEv?.EventTimestamp,
                mappedSensors));

            switch (connectivity)
            {
                case "ONLINE": onlineEq++; break;
                case "DEGRADED": degradedEq++; break;
                case "OFFLINE": offlineEq++; break;
                default: unknownEq++; break;
            }

            totalSensorsSum += totalSensors;
            totalOnlineSum += sensorsOnline;
            totalOfflineSum += sensorsOffline;
        }

        return new EquipmentDeviceEventsResponse(
            new EquipmentDeviceStatusSummaryDto(
                items.Count,
                onlineEq,
                degradedEq,
                offlineEq,
                unknownEq,
                totalSensorsSum,
                totalOnlineSum,
                totalOfflineSum),
            items);
    }

    public async Task<EquipmentDeviceEventHistoryResponse> GetDeviceEventHistoryAsync(
        Guid clientId,
        Guid siteId,
        string? equipmentId,
        string? deviceId,
        int count,
        CancellationToken ct)
    {
        var take = Math.Clamp(count, 1, 200);
        var query = db.EquipmentSensorEvents.AsNoTracking();
        if (clientId != Guid.Empty)
            query = query.Where(x => x.ClientId == clientId);
        if (siteId != Guid.Empty)
            query = query.Where(x => x.SiteId == siteId);
        if (!string.IsNullOrWhiteSpace(equipmentId))
        {
            var normEq = equipmentId.Trim().ToUpperInvariant();
            query = query.Where(x => x.EquipmentId == normEq);
        }
        if (!string.IsNullOrWhiteSpace(deviceId))
        {
            var normDev = deviceId.Trim();
            query = query.Where(x => x.DeviceId == normDev);
        }

        var rows = await query
            .OrderByDescending(x => x.EventTimestamp)
            .ThenByDescending(x => x.ReceivedAt)
            .Take(take)
            .ToListAsync(ct);

        var items = rows
            .Select(r => MapStoredEvent(r, DeriveEventConnectivity(r)))
            .ToList();
        return new EquipmentDeviceEventHistoryResponse(items);
    }

    public async Task<int> MarkStaleEquipmentOfflineAsync(CancellationToken ct = default)
    {
        var now = DateTimeOffset.UtcNow;
        var candidates = await db.EquipmentDevices
            .Where(d => d.IsActive
                     && d.LastHeartbeatAt != null
                     && d.ConnectivityStatus != "OFFLINE")
            .ToListAsync(ct);

        var staleDevices = candidates
            .Where(d => (now - d.LastHeartbeatAt!.Value).TotalSeconds > Math.Max(15, d.HeartbeatTimeoutSeconds))
            .ToList();

        if (staleDevices.Count == 0)
        {
            return 0;
        }

        var stalePks = staleDevices.Select(d => d.EquipmentPk).ToHashSet();
        var sensors = await db.EquipmentSensors
            .Where(s => stalePks.Contains(s.EquipmentPk))
            .ToListAsync(ct);
        var sensorsByEqPk = sensors.GroupBy(s => s.EquipmentPk).ToDictionary(g => g.Key, g => g.ToList());

        var notifications = new List<EquipmentHealthNotificationDto>(staleDevices.Count);

        foreach (var dev in staleDevices)
        {
            var eqSensors = sensorsByEqPk.TryGetValue(dev.EquipmentPk, out var list) ? list : [];
            var timeout = Math.Max(15, dev.HeartbeatTimeoutSeconds);

            foreach (var sensor in eqSensors)
            {
                if (!sensor.Enabled)
                {
                    continue;
                }

                var sensorTimedOut = !sensor.LastHeartbeatAt.HasValue
                    || (now - sensor.LastHeartbeatAt.Value).TotalSeconds > timeout;
                if (sensorTimedOut && sensor.Status != "OFFLINE")
                {
                    sensor.Status = "OFFLINE";
                    sensor.StatusReason = "Heartbeat timeout";
                    sensor.LastStatusChangeAt = now;
                    sensor.UpdatedAt = now;
                }
            }

            dev.ConnectivityStatus = "OFFLINE";
            dev.UpdatedAt = now;

            var sensorDtos = eqSensors
                .OrderBy(s => s.SensorName)
                .ThenBy(s => s.SensorId)
                .Select(s => EquipmentHealthHelper.MapSensorDto(s, dev.HeartbeatTimeoutSeconds, now))
                .ToList();

            var enabledSensors = eqSensors.Where(s => s.Enabled).ToList();
            var sensorsOff = enabledSensors.Count(s => s.Status is "OFFLINE" or "FAULT");
            var sensorsOn = enabledSensors.Count(s => s.Status == "ONLINE");

            await db.EquipmentSensorEvents.AddAsync(new YardEquipmentSensorEvent
            {
                ClientId = dev.ClientId,
                SiteId = dev.SiteId,
                EventId = $"TIMEOUT-{dev.EquipmentId}-{now:yyyyMMddHHmmssfff}",
                EquipmentId = dev.EquipmentId,
                DeviceId = dev.EdgeDeviceId ?? dev.EquipmentId,
                TotalSensors = eqSensors.Count,
                SensorsOn = sensorsOn,
                SensorsOff = sensorsOff,
                SensorsJson = JsonSerializer.Serialize(sensorDtos, JsonOptions),
                EventTimestamp = now,
                ReceivedAt = now
            }, ct);

            notifications.Add(new EquipmentHealthNotificationDto(
                dev.ClientId,
                dev.SiteId,
                dev.EquipmentId,
                dev.EdgeDeviceId,
                "OFFLINE",
                eqSensors.Count,
                sensorsOn,
                sensorsOff,
                now,
                Trigger: "HEARTBEAT_TIMEOUT"));
        }

        await db.SaveChangesAsync(ct);

        if (taskNotifier is not null)
        {
            foreach (var notification in notifications)
            {
                await SafeNotifyHealthAsync(notification, ct);
            }
        }

        return staleDevices.Count;
    }

    private async Task<(YardEquipment Equipment, YardEquipmentDevice? Device)> ResolveEquipmentAndDeviceAsync(
        Guid clientId,
        Guid siteId,
        string? equipmentId,
        string? deviceId,
        bool createDeviceIfMissing,
        CancellationToken ct)
    {
        YardEquipment? equipment = null;
        YardEquipmentDevice? matchedDevice = null;

        if (!string.IsNullOrWhiteSpace(equipmentId))
        {
            var normEq = equipmentId.Trim().ToUpperInvariant();
            equipment = await db.Equipment
                .Where(x => (clientId == Guid.Empty || x.ClientId == clientId)
                         && (siteId == Guid.Empty || x.SiteId == siteId || x.SiteId == Guid.Empty)
                         && x.EquipmentId == normEq)
                .OrderByDescending(x => x.SiteId == siteId)
                .FirstOrDefaultAsync(ct)
                ?? throw new NotFoundException($"Equipment '{equipmentId}' is not registered for this site.");

            matchedDevice = await db.EquipmentDevices.FirstOrDefaultAsync(d => d.EquipmentPk == equipment.Id, ct);
        }
        else
        {
            var normDev = (deviceId ?? string.Empty).Trim();
            var deviceMatches = await db.EquipmentDevices
                .Where(d => (clientId == Guid.Empty || d.ClientId == clientId)
                         && (siteId == Guid.Empty || d.SiteId == siteId || d.SiteId == Guid.Empty)
                         && d.EdgeDeviceId != null
                         && d.EdgeDeviceId.ToUpper() == normDev.ToUpperInvariant())
                .ToListAsync(ct);

            if (deviceMatches.Count > 1)
            {
                throw new ConflictException($"DeviceId '{deviceId}' maps to multiple equipment units. Supply EquipmentId explicitly.");
            }

            matchedDevice = deviceMatches.FirstOrDefault()
                ?? throw new NotFoundException($"No yard equipment registered with EdgeDeviceId '{deviceId}' for this site.");

            equipment = await db.Equipment.FirstOrDefaultAsync(x => x.Id == matchedDevice.EquipmentPk, ct)
                ?? throw new NotFoundException($"Equipment '{matchedDevice.EquipmentId}' is not registered for this site.");
        }

        if (matchedDevice is null && createDeviceIfMissing)
        {
            var now = DateTimeOffset.UtcNow;
            matchedDevice = new YardEquipmentDevice
            {
                ClientId = equipment.ClientId,
                SiteId = equipment.SiteId != Guid.Empty ? equipment.SiteId : siteId,
                EquipmentPk = equipment.Id,
                EquipmentId = equipment.EquipmentId,
                IsActive = true,
                ConnectivityStatus = "UNKNOWN",
                HeartbeatTimeoutSeconds = EquipmentHealthHelper.DefaultHeartbeatTimeoutSeconds,
                CreatedAt = now,
                UpdatedAt = now
            };
            await db.EquipmentDevices.AddAsync(matchedDevice, ct);
        }

        return (equipment, matchedDevice);
    }

    private static EquipmentDeviceEventDto MapStoredEvent(
        YardEquipmentSensorEvent record,
        string connectivityStatus)
    {
        IReadOnlyList<EquipmentSensorDto> sensors;
        try
        {
            sensors = JsonSerializer.Deserialize<List<EquipmentSensorDto>>(record.SensorsJson, JsonOptions) ?? [];
        }
        catch (JsonException)
        {
            sensors = [];
        }

        return new EquipmentDeviceEventDto(
            record.Id,
            record.EventId,
            record.EquipmentId,
            record.DeviceId,
            connectivityStatus,
            record.TotalSensors,
            record.SensorsOn,
            record.SensorsOff,
            sensors,
            record.EventTimestamp,
            record.ReceivedAt);
    }

    private static string DeriveEventConnectivity(YardEquipmentSensorEvent ev)
    {
        if (ev.TotalSensors == 0)
        {
            return "UNKNOWN";
        }
        if (ev.SensorsOn == 0 && ev.SensorsOff > 0)
        {
            return "OFFLINE";
        }
        if (ev.SensorsOff > 0)
        {
            return "DEGRADED";
        }
        return "ONLINE";
    }

    private async Task SafeNotifyHealthAsync(EquipmentHealthNotificationDto notification, CancellationToken ct)
    {
        try
        {
            await taskNotifier!.NotifyEquipmentHealthChangedAsync(notification, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger?.LogWarning(ex, "Failed to dispatch SignalR equipment health notification for {EquipmentId}.", notification.EquipmentId);
        }
    }
}
