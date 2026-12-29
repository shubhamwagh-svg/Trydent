using CFS.Admin.Application.Abstractions;
using CFS.Admin.Domain;

namespace CFS.Admin.Application.Common;

public static class AuthorizationRules
{
    public static bool CanManageClient(ICurrentUser currentUser, Guid clientId)
    {
        if (currentUser.IsInRole(SystemRoles.SystemAdmin)) return true;

        // Once a contextual token is selected, never allow the token to escape that active client.
        if (currentUser.ClientId.HasValue)
            return currentUser.ClientId.Value == clientId && currentUser.IsInRole(SystemRoles.ClientAdmin);

        // Context-free login/refresh tokens use scoped assignment claims.
        return currentUser.HasClientRole(clientId, SystemRoles.ClientAdmin);
    }

    public static bool CanManageSite(ICurrentUser currentUser, Guid clientId, Guid siteId)
    {
        if (CanManageClient(currentUser, clientId)) return true;

        // A selected site context is authoritative and cannot be replaced by another assigned site claim.
        if (currentUser.SiteId.HasValue)
            return currentUser.ClientId == clientId && currentUser.SiteId.Value == siteId && currentUser.IsInRole(SystemRoles.SiteAdmin);

        return currentUser.HasSiteRole(siteId, SystemRoles.SiteAdmin);
    }
}
