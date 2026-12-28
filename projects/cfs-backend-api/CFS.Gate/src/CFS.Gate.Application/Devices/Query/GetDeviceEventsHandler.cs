using CFS.Gate.Application.Abstractions.Persistence;
using CFS.Gate.Application.Abstractions.Security;
using CFS.Gate.Application.Common.Exceptions;
using CFS.Gate.Application.Common.Security;
using CFS.Gate.Application.Devices.Command;
using CFS.Gate.Application.Devices.Dto;
using MediatR;

namespace CFS.Gate.Application.Devices.Query;

public sealed class GetDeviceEventsHandler(
    IDeviceEventRepository deviceEvents,
    IRequestContextAccessor requestContext)
    : IRequestHandler<GetDeviceEventsQuery, IReadOnlyList<DeviceEventResponseDto>>
{
    public async Task<IReadOnlyList<DeviceEventResponseDto>> Handle(GetDeviceEventsQuery request, CancellationToken ct)
    {
        var ctx = ResolveReadContext();

        var criteria = new DeviceEventSearchCriteria(
            request.DeviceId,
            request.Location,
            request.EventId,
            request.From,
            request.To);

        var latest = await deviceEvents.GetLatestAsync(ctx.ClientId, ctx.SiteId, criteria, ct);
        return latest.Select(RecordDeviceEventHandler.Map).ToArray();
    }

    private RequestContext ResolveReadContext()
    {
        try
        {
            return requestContext.GetRequiredContext(GatePermissions.DevicesRead);
        }
        catch (ForbiddenException)
        {
            try
            {
                return requestContext.GetRequiredContext(GatePermissions.GateEventsRead);
            }
            catch (ForbiddenException)
            {
                return requestContext.GetRequiredContext(GatePermissions.VisitsRead);
            }
        }
    }
}
