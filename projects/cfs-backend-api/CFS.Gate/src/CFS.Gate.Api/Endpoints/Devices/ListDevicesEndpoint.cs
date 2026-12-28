using CFS.Gate.Application.Common.Exceptions;
using CFS.Gate.Application.Devices.Query;
using FastEndpoints;
using MediatR;

namespace CFS.Gate.Api.Endpoints.Devices;
public sealed class ListDevicesEndpoint(ISender sender):Endpoint<ListDevicesRequest,IReadOnlyList<ListDeviceResponse>>
{
    public override void Configure()
    {
        Get("gate/devices");AuthSchemes("Bearer");Policies("gate-events.view|gate.devices.read|site-settings.view");
        Tags("Devices");
        Summary(s=>{s.Summary="List Gate devices for the selected tenant/site";s.Description="X-Client-Id and X-Site-Id are required headers. For non-SystemAdmin users, X-Client-Id must match the client scope in the authenticated CFS.Admin token.";});
    }
    public override async Task HandleAsync(ListDevicesRequest request,CancellationToken ct)
    {
        if(!Guid.TryParse(request.ClientId,out _))throw new BadRequestException("X-Client-Id header is required and must be a valid GUID.");
        if(!Guid.TryParse(request.SiteId,out _))throw new BadRequestException("X-Site-Id header is required and must be a valid GUID.");
        var result=await sender.Send(new ListDevicesQuery(),ct);await Send.OkAsync(result.Select(d=>new ListDeviceResponse(d.Id,d.DeviceId,d.Name,d.IsActive)).ToArray(),ct);
    }
}
