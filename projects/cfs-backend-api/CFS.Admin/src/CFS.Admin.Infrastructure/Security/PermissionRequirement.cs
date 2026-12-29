using Microsoft.AspNetCore.Authorization;

namespace CFS.Admin.Infrastructure.Security;

public sealed class PermissionRequirement : IAuthorizationRequirement
{
    public IReadOnlyList<string> Permissions { get; }

    public PermissionRequirement(params string[] permissions)
    {
        ArgumentNullException.ThrowIfNull(permissions);
        Permissions = permissions;
    }
}
