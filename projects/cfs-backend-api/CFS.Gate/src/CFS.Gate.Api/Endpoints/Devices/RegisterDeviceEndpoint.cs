using CFS.Gate.Application.Devices.Command;
using FastEndpoints;
using MediatR;

namespace CFS.Gate.Api.Endpoints.Devices;
public sealed class RegisterDeviceEndpoint(ISender sender):Endpoint<RegisterDeviceRequest,RegisterDeviceResponse>
{
    public override void Configure()
    {
        Post("gate/devices");AuthSchemes("Bearer");Policies("gate-events.manage|gate.devices.manage|site-settings.manage");
        Tags("Devices");
        Summary(s=>{s.Summary="Register or update a Gate device";s.Description="Requires gate.devices.manage. SystemAdmin is read-only by default and cannot register devices.";});
    }
    public override async Task HandleAsync(RegisterDeviceRequest request,CancellationToken ct)
    {
        var result=await sender.Send(new RegisterDeviceCommand(request.DeviceId,request.Name,request.IsActive),ct);
        await Send.OkAsync(new RegisterDeviceResponse(result.Id,result.DeviceId,result.Name,result.IsActive),ct);
    }
}
