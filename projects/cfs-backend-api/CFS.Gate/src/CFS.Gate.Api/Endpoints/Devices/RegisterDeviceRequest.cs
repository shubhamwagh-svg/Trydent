using CFS.Gate.Api.Endpoints.Common;

namespace CFS.Gate.Api.Endpoints.Devices; 
public sealed class RegisterDeviceRequest:TenantScopedRequest
{
    public string DeviceId{get;set;}=string.Empty;
    public string Name{get;set;}=string.Empty;
    public bool IsActive{get;set;}=true;}
