using FastEndpoints;

namespace CFS.Gate.Api.Endpoints.Devices; 
public sealed class ListDevicesRequest
{
    [FromHeader("X-Client-Id")]
    public string ClientId{get;set;}=string.Empty;

    [FromHeader("X-Site-Id")]
    public string SiteId{get;set;}=string.Empty;}
