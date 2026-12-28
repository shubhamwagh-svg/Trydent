namespace CFS.Gate.Api.Endpoints.Devices; 
public sealed record RegisterDeviceResponse(Guid Id,string DeviceId,string Name,bool IsActive);
