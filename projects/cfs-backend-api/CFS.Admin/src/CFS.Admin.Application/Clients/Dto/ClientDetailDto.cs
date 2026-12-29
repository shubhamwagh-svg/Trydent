namespace CFS.Admin.Application.Clients;

public sealed record ClientSiteSummaryDto(
    Guid Id,
    string Name,
    string Code,
    string Status,
    string? City,
    string? State,
    bool IsActive);

public sealed record ClientDetailDto(
    Guid Id,
    string Name,
    string Code,
    string? Domain,
    string? LogoKey,
    string? LogoUrl,
    string? ContactName,
    string? ContactEmail,
    string? ContactPhone,
    string? PlanId,
    DateTimeOffset? SubscriptionStart,
    DateTimeOffset? SubscriptionEnd,
    string Status,
    int SiteCount,
    int UserCount,
    bool IsActive,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt,
    IReadOnlyList<ClientSiteSummaryDto> Sites);

public sealed record ClientSummaryCountItemDto(int Count, int ChangeInRange);

public sealed record ClientSummaryCountsDto(
    ClientSummaryCountItemDto Total,
    ClientSummaryCountItemDto Active,
    ClientSummaryCountItemDto Inactive,
    ClientSummaryCountItemDto Suspended,
    ClientSummaryCountItemDto Pending);

public sealed record ClientQueryFilter(
    int Page = 1,
    int PageSize = 10,
    string? Sort = null,
    string? Search = null,
    string? Status = null,
    string? PlanId = null,
    DateTimeOffset? From = null,
    DateTimeOffset? To = null);
