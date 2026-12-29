using System.Security.Claims;
using CFS.Admin.Application.Abstractions;

namespace CFS.Admin.Api;

public sealed class RequestContext(IHttpContextAccessor accessor) : IRequestContext
{
    private HttpContext? Http => accessor.HttpContext;
    public string? IpAddress => Http?.Connection.RemoteIpAddress?.ToString();
    public string? UserAgent => Http?.Request.Headers.UserAgent.ToString();
    public string? CorrelationId => Http?.TraceIdentifier;
}
