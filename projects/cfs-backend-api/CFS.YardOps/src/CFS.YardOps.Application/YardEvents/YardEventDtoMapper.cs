using System.Text.Json;
using CFS.YardOps.Domain.Entities;
using CFS.YardOps.Domain.Enums;

namespace CFS.YardOps.Application.YardEvents;

internal static class YardEventDtoMapper
{
    public static YardEventDto MapToDto(YardEvent x)
    {
        IReadOnlyList<YardEventSensorDto> sensors = [];
        if (!string.IsNullOrWhiteSpace(x.SensorsJson))
        {
            try
            {
                sensors = JsonSerializer.Deserialize<List<YardEventSensorDto>>(x.SensorsJson) ?? [];
            }
            catch
            {
                sensors = [];
            }
        }

        if (sensors.Count == 0 && (x.SensorType != null || x.SensorId != null || x.DistanceMm.HasValue))
        {
            sensors = [new YardEventSensorDto(x.SensorType, x.SensorId, x.DistanceMm, x.PickupDetected, x.DropDetected, x.SensorTimestamp)];
        }

        var gps = new YardEventGpsDto(
            Latitude: x.GpsPoint.Y,
            Longitude: x.GpsPoint.X,
            Altitude: x.Altitude,
            AccuracyMeters: x.AccuracyMeters,
            FixType: x.FixType,
            Satellites: x.Satellites,
            Hdop: x.Hdop,
            Timestamp: x.GpsTimestamp
        );

        return new YardEventDto(
            x.Id,
            x.SourceEventId,
            x.VisitId,
            x.EventType,
            x.EventStatus.ToString().ToUpperInvariant(),
            x.DeviceId,
            x.CapturedAt,
            x.EventTimestamp,
            x.ContainerNumber,
            x.ContainerConfidence,
            x.ContainerSize == ContainerSize.Ft20 ? "20FT" : "40FT",
            x.GpsPoint.Y,
            x.GpsPoint.X,
            x.Altitude,
            x.AccuracyMeters,
            x.FixType,
            x.Satellites,
            x.Hdop,
            x.GpsTimestamp,
            x.SensorType,
            x.SensorId,
            x.DistanceMm,
            x.PickupDetected,
            x.DropDetected,
            x.SensorTimestamp,
            x.ParkingSpotId,
            x.ParkingSpotName,
            x.PlacementId,
            x.CreatedAt,
            x.Images.Select(img => new YardEventImageDto(
                img.Id,
                img.ImageType,
                img.CameraId,
                img.CapturedAt,
                img.Url,
                img.ContentType,
                img.SizeBytes
            )).ToList(),
            sensors,
            Gps: gps,
            Tier: x.Tier,
            IsGateOut: x.IsGateOut,
            MachineId: x.MachineId,
            CreatedByUserId: x.CreatedByUserId,
            CreatedBy: x.CreatedBy,
            UpdatedByUserId: x.UpdatedByUserId,
            UpdatedBy: x.UpdatedBy,
            UpdatedAt: x.UpdatedAt,
            CompletedBy: x.CompletedBy,
            TaskId: x.TaskId
        );
    }
}
