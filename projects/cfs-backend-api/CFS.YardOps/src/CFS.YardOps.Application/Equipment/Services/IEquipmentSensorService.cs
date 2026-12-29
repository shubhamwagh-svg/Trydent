using CFS.YardOps.Application.Equipment.DTOs;

namespace CFS.YardOps.Application.Equipment.Services;

public interface IEquipmentSensorService
{
    Task<IReadOnlyList<EquipmentSensorDto>> GetEquipmentSensorsAsync(
        Guid clientId,
        Guid siteId,
        string equipmentId,
        CancellationToken ct);

    Task<IReadOnlyList<EquipmentSensorDto>> UpsertSensorsAsync(
        Guid clientId,
        Guid siteId,
        string equipmentId,
        UpsertEquipmentSensorsRequest request,
        string performedBy,
        CancellationToken ct);

    Task<EquipmentDeviceEventDto> RecordDeviceEventAsync(
        Guid clientId,
        Guid siteId,
        RecordEquipmentDeviceEventCommand command,
        CancellationToken ct);

    Task<EquipmentDeviceEventsResponse> GetLatestDeviceEventsAsync(
        Guid clientId,
        Guid siteId,
        EquipmentDeviceEventsQuery query,
        CancellationToken ct);

    Task<EquipmentDeviceEventHistoryResponse> GetDeviceEventHistoryAsync(
        Guid clientId,
        Guid siteId,
        string? equipmentId,
        string? deviceId,
        int count,
        CancellationToken ct);

    Task<int> MarkStaleEquipmentOfflineAsync(CancellationToken ct = default);
}
