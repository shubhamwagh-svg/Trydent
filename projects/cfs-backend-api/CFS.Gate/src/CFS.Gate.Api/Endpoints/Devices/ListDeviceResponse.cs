namespace CFS.Gate.Api.Endpoints.Devices;
public sealed record ListDeviceResponse(Guid Id,string DeviceId,string Name,bool IsActive);
