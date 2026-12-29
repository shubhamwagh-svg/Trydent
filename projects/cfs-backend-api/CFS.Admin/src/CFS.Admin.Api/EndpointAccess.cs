using CFS.Admin.Domain;

namespace CFS.Admin.Api;

/// <summary>
/// Defines which authenticated roles can enter each endpoint.
/// Resource/scope authorization is enforced in Application handlers.
/// </summary>
public static class EndpointAccess
{
    public static readonly string[] ClientsRead =
    [
        SystemRoles.SystemAdmin,
        SystemRoles.ClientAdmin
    ];

    public static readonly string[] ClientsManage =
    [
        SystemRoles.SystemAdmin
    ];

    public static readonly string[] SitesRead =
    [
        SystemRoles.SystemAdmin,
        SystemRoles.ClientAdmin,
        SystemRoles.SiteAdmin,
        SystemRoles.User
    ];

    public static readonly string[] SitesCreate =
    [
        SystemRoles.SystemAdmin,
        SystemRoles.ClientAdmin
    ];

    public static readonly string[] SitesUpdateOrActivate =
    [
        SystemRoles.SystemAdmin,
        SystemRoles.ClientAdmin,
        SystemRoles.SiteAdmin
    ];

    public static readonly string[] Users =
    [
        SystemRoles.SystemAdmin,
        SystemRoles.ClientAdmin,
        SystemRoles.SiteAdmin,
        SystemRoles.User
    ];

    public static readonly string[] RolesRead =
    [
        SystemRoles.SystemAdmin,
        SystemRoles.ClientAdmin,
        SystemRoles.SiteAdmin,
        SystemRoles.User
    ];

    public static readonly string[] RolesManage =
    [
        SystemRoles.SystemAdmin,
        SystemRoles.ClientAdmin,
        SystemRoles.SiteAdmin
    ];

    public static readonly string[] SystemAdminGrantRevoke =
    [
        SystemRoles.SystemAdmin
    ];

    public static readonly string[] ClientRoleAssignment =
    [
        SystemRoles.SystemAdmin,
        SystemRoles.ClientAdmin
    ];

    public static readonly string[] SiteRoleAssignment =
    [
        SystemRoles.SystemAdmin,
        SystemRoles.ClientAdmin,
        SystemRoles.SiteAdmin
    ];

    public static readonly string[] Dashboard =
    [
        SystemRoles.SystemAdmin,
        SystemRoles.ClientAdmin,
        SystemRoles.SiteAdmin,
        SystemRoles.User
    ];
}