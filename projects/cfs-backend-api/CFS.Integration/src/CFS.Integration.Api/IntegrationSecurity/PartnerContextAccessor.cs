using CFS.Integration.Application.Abstractions.Security;
using CFS.Integration.Application.Common.Exceptions;
using CFS.Integration.Domain.Entities;

namespace CFS.Integration.Api.IntegrationSecurity;

public sealed class PartnerContextAccessor(IHttpContextAccessor httpContextAccessor) : IPartnerContextAccessor
{
    public IntegrationPartner GetRequiredPartner()
    {
        var context = httpContextAccessor.HttpContext
            ?? throw new UnauthorizedException("No active HTTP request.");
        if (context.Items.TryGetValue(PartnerAuthenticationMiddleware.PartnerItemKey, out var value)
            && value is IntegrationPartner partner)
            return partner;
        throw new UnauthorizedException("Integration partner authentication is required.");
    }
}
