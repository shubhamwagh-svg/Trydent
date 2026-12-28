using CFS.Gate.Application.Abstractions.Persistence;
using CFS.Gate.Application.Abstractions.Security;
using CFS.Gate.Application.Common.Security;
using CFS.Gate.Application.Devices.Dto;
using MediatR;

namespace CFS.Gate.Application.Devices.Query;
public sealed class ListDevicesHandler(IGateDeviceRepository repo,IRequestContextAccessor ctx):IRequestHandler<ListDevicesQuery,IReadOnlyList<DeviceDto>>
{
    public async Task<IReadOnlyList<DeviceDto>> Handle(ListDevicesQuery request,CancellationToken ct)
    {
        var c=ctx.GetRequiredContext(GatePermissions.DevicesRead);var items=await repo.ListAsync(c.ClientId,c.SiteId,ct);
        return items.Select(d=>new DeviceDto(d.Id,d.DeviceId,d.Name,d.IsActive)).ToArray();
    }
}
