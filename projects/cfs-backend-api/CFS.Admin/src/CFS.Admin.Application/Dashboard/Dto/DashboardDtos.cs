namespace CFS.Admin.Application.Dashboard;

public sealed record DashboardSubscriptionValueDto(decimal Amount, string Currency, string Status);

public sealed record DashboardSummaryDto(
    int TotalTenants,
    int TenantsAdded,
    int TotalSites,
    int SitesAdded,
    int ActiveUsers,
    double ActiveUsersChangePercent,
    DashboardSubscriptionValueDto SubscriptionValue);

public sealed record TenantGrowthPointDto(string Month, int NewTenants, int RunningTotal);

public sealed record ActiveUsersTrendPointDto(string Month, int ActiveUsers);

public sealed record SitesByStatusDto(int Active, int Maintenance, int Inactive, int Suspended, int Total);

public sealed record RecentActivityDto(long Id, string Type, string Title, string Description, DateTimeOffset Time, string IconKey);

public sealed record NotificationDto(Guid Id, string Title, string? Message, string? Type, bool IsRead, DateTimeOffset CreatedAt);

public sealed record NotificationListDto(IReadOnlyList<NotificationDto> Items, int UnreadCount);
