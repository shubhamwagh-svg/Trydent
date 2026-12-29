using Ardalis.Result;
using CFS.Admin.Application.Abstractions;
using CFS.Admin.Domain;
using MediatR;

namespace CFS.Admin.Application.Dashboard;

public sealed record GetDashboardSummaryQuery(DateTimeOffset? From = null, DateTimeOffset? To = null)
    : IRequest<Result<DashboardSummaryDto>>;

public sealed record GetTenantGrowthQuery(int Months = 6)
    : IRequest<Result<IReadOnlyList<TenantGrowthPointDto>>>;

public sealed record GetActiveUsersTrendQuery(int Months = 6)
    : IRequest<Result<IReadOnlyList<ActiveUsersTrendPointDto>>>;

public sealed record GetSitesByStatusQuery()
    : IRequest<Result<SitesByStatusDto>>;

public sealed record GetRecentActivityQuery(int Limit = 10)
    : IRequest<Result<IReadOnlyList<RecentActivityDto>>>;

public sealed record GetNotificationsQuery(Guid? UserId = null)
    : IRequest<Result<NotificationListDto>>;

public sealed record MarkNotificationReadCommand(Guid Id, Guid? UserId = null)
    : IRequest<Result>;

public sealed record MarkAllNotificationsReadCommand(Guid? UserId = null)
    : IRequest<Result>;

public sealed class DashboardHandlers(IAdminRepository repository, ICurrentUser currentUser)
    : IRequestHandler<GetDashboardSummaryQuery, Result<DashboardSummaryDto>>,
      IRequestHandler<GetTenantGrowthQuery, Result<IReadOnlyList<TenantGrowthPointDto>>>,
      IRequestHandler<GetActiveUsersTrendQuery, Result<IReadOnlyList<ActiveUsersTrendPointDto>>>,
      IRequestHandler<GetSitesByStatusQuery, Result<SitesByStatusDto>>,
      IRequestHandler<GetRecentActivityQuery, Result<IReadOnlyList<RecentActivityDto>>>,
      IRequestHandler<GetNotificationsQuery, Result<NotificationListDto>>,
      IRequestHandler<MarkNotificationReadCommand, Result>,
      IRequestHandler<MarkAllNotificationsReadCommand, Result>
{
    public async Task<Result<DashboardSummaryDto>> Handle(GetDashboardSummaryQuery request, CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated) return Result<DashboardSummaryDto>.Unauthorized();
        var from = request.From ?? DateTimeOffset.UtcNow.AddDays(-30);
        var to = request.To ?? DateTimeOffset.UtcNow;
        var summary = await repository.GetDashboardSummaryAsync(from, to, ct);
        return Result<DashboardSummaryDto>.Success(summary);
    }

    public async Task<Result<IReadOnlyList<TenantGrowthPointDto>>> Handle(GetTenantGrowthQuery request, CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated) return Result<IReadOnlyList<TenantGrowthPointDto>>.Unauthorized();
        var data = await repository.GetTenantGrowthAsync(request.Months, ct);
        return Result<IReadOnlyList<TenantGrowthPointDto>>.Success(data);
    }

    public async Task<Result<IReadOnlyList<ActiveUsersTrendPointDto>>> Handle(GetActiveUsersTrendQuery request, CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated) return Result<IReadOnlyList<ActiveUsersTrendPointDto>>.Unauthorized();
        var data = await repository.GetActiveUsersTrendAsync(request.Months, ct);
        return Result<IReadOnlyList<ActiveUsersTrendPointDto>>.Success(data);
    }

    public async Task<Result<SitesByStatusDto>> Handle(GetSitesByStatusQuery request, CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated) return Result<SitesByStatusDto>.Unauthorized();
        var data = await repository.GetSitesByStatusAsync(ct);
        return Result<SitesByStatusDto>.Success(data);
    }

    public async Task<Result<IReadOnlyList<RecentActivityDto>>> Handle(GetRecentActivityQuery request, CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated) return Result<IReadOnlyList<RecentActivityDto>>.Unauthorized();
        var data = await repository.GetRecentActivityAsync(request.Limit, ct);
        return Result<IReadOnlyList<RecentActivityDto>>.Success(data);
    }

    public async Task<Result<NotificationListDto>> Handle(GetNotificationsQuery request, CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated) return Result<NotificationListDto>.Unauthorized();
        var userId = request.UserId ?? (currentUser.UserId != Guid.Empty ? currentUser.UserId : null);
        var data = await repository.GetNotificationsAsync(userId, ct);
        return Result<NotificationListDto>.Success(data);
    }

    public async Task<Result> Handle(MarkNotificationReadCommand request, CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated) return Result.Unauthorized();
        var userId = request.UserId ?? (currentUser.UserId != Guid.Empty ? currentUser.UserId : null);
        var success = await repository.MarkNotificationReadAsync(request.Id, userId, ct);
        return success ? Result.Success() : Result.NotFound();
    }

    public async Task<Result> Handle(MarkAllNotificationsReadCommand request, CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated) return Result.Unauthorized();
        var userId = request.UserId ?? (currentUser.UserId != Guid.Empty ? currentUser.UserId : null);
        await repository.MarkAllNotificationsReadAsync(userId, ct);
        return Result.Success();
    }
}
