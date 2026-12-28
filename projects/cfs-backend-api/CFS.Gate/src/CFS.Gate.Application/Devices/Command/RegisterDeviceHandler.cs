using CFS.Gate.Application.Abstractions.Persistence;
using CFS.Gate.Application.Abstractions.Security;
using CFS.Gate.Application.Common.Security;
using CFS.Gate.Application.Devices.Dto;
using CFS.Gate.Domain.Entities;
using MediatR;

namespace CFS.Gate.Application.Devices.Command;
public sealed class RegisterDeviceHandler(IGateDeviceRepository repo,IUnitOfWork uow,IRequestContextAccessor ctx):IRequestHandler<RegisterDeviceCommand,DeviceDto>
{
    public async Task<DeviceDto> Handle(RegisterDeviceCommand request,CancellationToken ct)
    {
        var c=ctx.GetRequiredContext(GatePermissions.DevicesManage);
        var d=await repo.GetAsync(c.ClientId,c.SiteId,request.DeviceId,ct);
        if(d is null){d=GateDevice.Create(c.ClientId,c.SiteId,request.DeviceId,request.Name,DateTimeOffset.UtcNow);
            repo.Add(d);}else d.Update(request.Name,request.IsActive,DateTimeOffset.UtcNow);await uow.SaveChangesAsync(ct);
        return new(d.Id,d.DeviceId,d.Name,d.IsActive);
    }
}
