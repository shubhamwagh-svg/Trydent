using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Ardalis.Result;
using CFS.Admin.Application.Abstractions;
using CFS.Admin.Domain;
using MediatR;

namespace CFS.Admin.Application.Authentication;

public sealed class GetMyNavigationModulesHandler(ICurrentUser currentUser)
    : IRequestHandler<GetMyNavigationModulesQuery, Result<IReadOnlyList<NavigationModuleDto>>>
{
    public Task<Result<IReadOnlyList<NavigationModuleDto>>> Handle(GetMyNavigationModulesQuery request, CancellationToken ct)
    {
        var isSystemAdmin = currentUser.IsInRole(SystemRoles.SystemAdmin);
        var isClientAdmin = currentUser.IsInRole(SystemRoles.ClientAdmin);
        var isSiteAdmin = currentUser.IsInRole(SystemRoles.SiteAdmin);

        var modules = new List<NavigationModuleDto>
        {
            new(
                Id: "dashboard",
                Title: "Dashboard",
                TransKey: "NAV.DASHBOARD",
                Icon: "dashboard",
                Route: "/dashboard",
                Order: 1
            ),
            new(
                Id: "gate-events",
                Title: "Gate Events",
                TransKey: "NAV.GATE_EVENTS",
                Icon: "sensor_occupied",
                Route: "/gate-events",
                Order: 2,
                Children: new List<NavigationModuleDto>
                {
                    new(
                        Id: "gate-in",
                        Title: "Gate In",
                        TransKey: "NAV.GATE_IN",
                        Icon: "login",
                        Route: "/gate-events/in",
                        Order: 1
                    ),
                    new(
                        Id: "gate-out",
                        Title: "Gate Out",
                        TransKey: "NAV.GATE_OUT",
                        Icon: "logout",
                        Route: "/gate-events/out",
                        Order: 2
                    )
                }
            ),
            new(
                Id: "tasks",
                Title: "Tasks",
                TransKey: "NAV.TASKS",
                Icon: "task_alt",
                Route: "/tasks",
                Order: 3
            ),
            new(
                Id: "inventory",
                Title: "Inventory",
                TransKey: "NAV.INVENTORY",
                Icon: "inventory_2",
                Route: "/inventory",
                Order: 4
            ),
            new(
                Id: "yard-map",
                Title: "Yard Map",
                TransKey: "NAV.YARD_MAP",
                Icon: "map",
                Route: "/yard-map",
                Order: 5
            ),
            new(
                Id: "reports",
                Title: "Reports",
                TransKey: "NAV.REPORTS",
                Icon: "bar_chart",
                Route: "/reports",
                Order: 6
            ),
            new(
                Id: "alerts",
                Title: "Alerts",
                TransKey: "NAV.ALERTS",
                Icon: "shield",
                Route: "/alerts",
                Order: 7
            ),
            new(
                Id: "stacker-operator",
                Title: "Stacker Operator",
                TransKey: "NAV.STACKER_OPERATOR",
                Icon: "precision_manufacturing",
                Route: "/stacker-operator",
                Order: 8
            )
        };

        // Admin module handling:
        // System Admin & Client Admin: See all admin submenus (Clients, Sites, Users, Roles)
        // Site Admin: See admin submenus (Sites, Users, Roles) with Clients HIDDEN
        // Regular User: Admin menu is completely HIDDEN
        if (isSystemAdmin || isClientAdmin)
        {
            modules.Add(new(
                Id: "admin",
                Title: "Admin",
                TransKey: "NAV.ADMIN",
                Icon: "settings",
                Route: "/admin",
                Order: 9,
                Children: new List<NavigationModuleDto>
                {
                    new(
                        Id: "clients",
                        Title: "Clients",
                        TransKey: "NAV.CLIENTS",
                        Icon: "business",
                        Route: "/clients",
                        Order: 1
                    ),
                    new(
                        Id: "sites",
                        Title: "Sites",
                        TransKey: "NAV.SITES",
                        Icon: "location_on",
                        Route: "/sites",
                        Order: 2
                    ),
                    new(
                        Id: "users",
                        Title: "Users",
                        TransKey: "NAV.USERS",
                        Icon: "people",
                        Route: "/users",
                        Order: 3
                    ),
                    new(
                        Id: "roles",
                        Title: "Roles",
                        TransKey: "NAV.ROLES",
                        Icon: "admin_panel_settings",
                        Route: "/roles",
                        Order: 4
                    )
                }
            ));
        }
        else if (isSiteAdmin)
        {
            modules.Add(new(
                Id: "admin",
                Title: "Admin",
                TransKey: "NAV.ADMIN",
                Icon: "settings",
                Route: "/admin",
                Order: 9,
                Children: new List<NavigationModuleDto>
                {
                    new(
                        Id: "sites",
                        Title: "Sites",
                        TransKey: "NAV.SITES",
                        Icon: "location_on",
                        Route: "/sites",
                        Order: 1
                    ),
                    new(
                        Id: "users",
                        Title: "Users",
                        TransKey: "NAV.USERS",
                        Icon: "people",
                        Route: "/users",
                        Order: 2
                    ),
                    new(
                        Id: "roles",
                        Title: "Roles",
                        TransKey: "NAV.ROLES",
                        Icon: "admin_panel_settings",
                        Route: "/roles",
                        Order: 3
                    )
                }
            ));
        }

        return Task.FromResult(Result<IReadOnlyList<NavigationModuleDto>>.Success(modules));
    }
}
