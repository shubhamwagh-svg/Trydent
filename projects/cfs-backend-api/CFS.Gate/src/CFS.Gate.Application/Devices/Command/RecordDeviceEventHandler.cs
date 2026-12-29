using System.Text.Json;
using CFS.Gate.Application.Abstractions.Persistence;
using CFS.Gate.Application.Abstractions.Security;
using CFS.Gate.Application.Common.Exceptions;
using CFS.Gate.Application.Common.Security;
using CFS.Gate.Application.Devices.Dto;
using CFS.Gate.Domain.Entities;
using CFS.Gate.Domain.Exceptions;
using MediatR;

namespace CFS.Gate.Application.Devices.Command;

public sealed class RecordDeviceEventHandler(
    IDeviceEventRepository deviceEvents,
    IGateDeviceRepository devices,
    IUnitOfWork unitOfWork,
    IRequestContextAccessor requestContext)
    : IRequestHandler<RecordDeviceEventCommand, DeviceEventResponseDto>
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public async Task<DeviceEventResponseDto> Handle(RecordDeviceEventCommand request, CancellationToken ct)
    {
        var tokenContexts = ResolveTokenContexts();
        var clientId = tokenContexts[0].ClientId;
        var authorizedSiteIds = tokenContexts.Select(x => x.SiteId).Distinct().ToArray();

        var normalizedDeviceId = request.DeviceId.Trim();
        var matchingDevices = await devices.FindByDeviceIdAsync(clientId, authorizedSiteIds, normalizedDeviceId, ct);

        RequestContext ctx;
        if (matchingDevices.Count == 1)
        {
            var device = matchingDevices[0];
            if (!device.IsActive)
            {
                throw new ForbiddenException("The supplied Gate device is not active.");
            }

            ctx = tokenContexts.FirstOrDefault(x => x.SiteId == device.SiteId) ?? tokenContexts[0];
        }
        else if (matchingDevices.Count > 1)
        {
            throw new ConflictException("DeviceId resolves to multiple authorized sites. Device identifiers must be unambiguous within the authenticated client scope.");
        }
        else if (authorizedSiteIds.Length == 1)
        {
            ctx = tokenContexts[0];
        }
        else
        {
            throw new ForbiddenException("The supplied Gate device is not registered within a site authorized by the token.");
        }

        var normalizedEventId = request.EventId.Trim();
        var existing = await deviceEvents.GetByEventIdAsync(ctx.ClientId, ctx.SiteId, normalizedEventId, ct);
        if (existing is not null)
        {
            return Map(existing);
        }

        var normalizedLocation = request.Location.Trim().ToUpperInvariant();
        var latest = await deviceEvents.GetLatestForDeviceLocationAsync(
            ctx.ClientId,
            ctx.SiteId,
            normalizedDeviceId,
            normalizedLocation,
            ct);

        if (latest is not null && !HasStatusChanged(latest, request))
        {
            return Map(latest);
        }

        var now = DateTimeOffset.UtcNow;
        var camerasJson = JsonSerializer.Serialize(request.Cameras, JsonOptions);

        try
        {
            var record = DeviceEventRecord.Create(
                ctx.ClientId,
                ctx.SiteId,
                normalizedEventId,
                normalizedDeviceId,
                request.Location,
                request.TotalCameras,
                request.CamerasOn,
                request.CamerasOff,
                camerasJson,
                request.Timestamp,
                now);

            deviceEvents.Add(record);
            await unitOfWork.SaveChangesAsync(ct);

            return Map(record);
        }
        catch (DomainRuleException ex)
        {
            throw new BadRequestException(ex.Message);
        }
        catch (PersistenceConflictException)
        {
            unitOfWork.ClearTracking();

            var duplicate = await deviceEvents.GetByEventIdAsync(ctx.ClientId, ctx.SiteId, normalizedEventId, ct);
            if (duplicate is not null)
            {
                return Map(duplicate);
            }

            throw new ConflictException("A concurrent device event conflicted with this request. Retry the request.");
        }
    }

    private IReadOnlyList<RequestContext> ResolveTokenContexts()
    {
        try
        {
            return requestContext.GetRequiredTokenContexts(GatePermissions.GateEventsCreate);
        }
        catch (ForbiddenException)
        {
            return requestContext.GetRequiredTokenContexts(GatePermissions.DevicesManage);
        }
    }

    internal static DeviceEventResponseDto Map(DeviceEventRecord record)
    {
        IReadOnlyList<DeviceCameraInput> cameras;
        try
        {
            cameras = JsonSerializer.Deserialize<List<DeviceCameraInput>>(record.CamerasJson, JsonOptions) ?? [];
        }
        catch (JsonException)
        {
            cameras = [];
        }

        return new DeviceEventResponseDto(
            record.Id,
            record.EventId,
            record.DeviceId,
            record.Location,
            record.TotalCameras,
            record.CamerasOn,
            record.CamerasOff,
            cameras,
            record.Timestamp,
            record.ReceivedAt);
    }

    private static bool HasStatusChanged(DeviceEventRecord latest, RecordDeviceEventCommand incoming)
    {
        if (latest.TotalCameras != incoming.TotalCameras ||
            latest.CamerasOn != incoming.CamerasOn ||
            latest.CamerasOff != incoming.CamerasOff)
        {
            return true;
        }

        IReadOnlyList<DeviceCameraInput> previousCameras;
        try
        {
            previousCameras = JsonSerializer.Deserialize<List<DeviceCameraInput>>(latest.CamerasJson, JsonOptions) ?? [];
        }
        catch (JsonException)
        {
            return true;
        }

        var incomingCameras = incoming.Cameras ?? [];
        if (previousCameras.Count != incomingCameras.Count)
        {
            return true;
        }

        var prevStatusByCamera = new Dictionary<string, (string Status, bool Enabled)>(StringComparer.OrdinalIgnoreCase);
        foreach (var prevCam in previousCameras)
        {
            var cameraId = (prevCam.CameraId ?? string.Empty).Trim();
            var prevState = ((prevCam.Status ?? string.Empty).Trim().ToUpperInvariant(), prevCam.Enabled);
            if (!prevStatusByCamera.TryAdd(cameraId, prevState))
            {
                return true;
            }
        }

        foreach (var cam in incomingCameras)
        {
            var cameraId = (cam.CameraId ?? string.Empty).Trim();
            if (!prevStatusByCamera.TryGetValue(cameraId, out var prevState))
            {
                return true;
            }

            var incomingStatus = (cam.Status ?? string.Empty).Trim().ToUpperInvariant();
            if (!string.Equals(prevState.Status, incomingStatus, StringComparison.Ordinal) ||
                prevState.Enabled != cam.Enabled)
            {
                return true;
            }
        }

        return false;
    }
}
