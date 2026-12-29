using CFS.Gate.Application.Common.Models;
using CFS.Gate.Application.GateEvents.Dto;
using CFS.Gate.Application.Images.Dto;
using CFS.Gate.Application.Reports.Dto;
using CFS.Gate.Application.Visits.Dto;
using CFS.Gate.Domain.Entities;
using CFS.Gate.Domain.Enums;

namespace CFS.Gate.Application.Abstractions.Persistence;

public interface IVisitRepository
{
    Task<Visit?> GetForUpdateAsync(Guid clientId, Guid siteId, string visitNumber, CancellationToken cancellationToken);
    Task<Visit?> GetVisitByEventIdAsync(Guid clientId, Guid siteId, Guid eventId, CancellationToken cancellationToken);
    Task<GateEvent?> GetEventAsync(Guid clientId, Guid siteId, string visitNumber, GateEventType eventType, CancellationToken cancellationToken);
    Task<GateEvent?> GetEventBySourceIdAsync(Guid clientId, Guid siteId, string sourceEventId, CancellationToken cancellationToken);
    Task<VisitDetailsDto?> GetDetailsAsync(Guid clientId, Guid siteId, string visitNumber, CancellationToken cancellationToken);
    Task<VisitDetailsDto?> GetDetailsAsync(Guid clientId, Guid siteId, string visitNumber, string? eventType, CancellationToken cancellationToken)
        => GetDetailsAsync(clientId, siteId, visitNumber, cancellationToken);
    Task<Visit?> FindOpenVisitByContainerAsync(Guid clientId, Guid siteId, string containerNumber, CancellationToken cancellationToken) => Task.FromResult<Visit?>(null);
    Task<bool> IsContainerInYardAsync(Guid clientId, Guid siteId, string containerNumber, CancellationToken cancellationToken) => Task.FromResult(false);
    Task<PagedResult<VisitListItemDto>> SearchAsync(Guid clientId, Guid siteId, VisitSearchCriteria criteria, CancellationToken cancellationToken);
    Task<PagedResult<GateMovementReportItemDto>> GetMovementReportAsync(Guid clientId, Guid siteId, GateMovementReportCriteria criteria, CancellationToken cancellationToken);
    Task<StoredImageDto?> GetImageAsync(Guid clientId, Guid siteId, string visitNumber, Guid imageId, CancellationToken cancellationToken);
    Task<GateCountsDto> GetGateCountsAsync(Guid clientId, Guid siteId, Guid userId, DateTimeOffset? targetDate, bool filterByUser, CancellationToken cancellationToken);
    Task<GateCountsDto> GetGateCountsAsync(Guid clientId, Guid siteId, Guid userId, DateTimeOffset? targetDate, bool filterByUser, DateTimeOffset? from, DateTimeOffset? to, CancellationToken cancellationToken)
        => GetGateCountsAsync(clientId, siteId, userId, targetDate, filterByUser, cancellationToken);
    Task<GateCountsSeriesResponse> GetGateCountsSeriesAsync(Guid clientId, Guid siteId, DateTimeOffset? from, DateTimeOffset? to, string bucket, string? tz, CancellationToken cancellationToken)
        => Task.FromResult(new GateCountsSeriesResponse(bucket, []));
    Task<PagedResult<VisitAuditDto>> GetAuditsAsync(Guid clientId, Guid siteId, string visitNumber, int page, int pageSize, CancellationToken cancellationToken)
        => Task.FromResult(new PagedResult<VisitAuditDto>([], page, pageSize, 0));
    Task<PagedResult<GateEditAuditItemDto>> GetSiteAuditsAsync(Guid clientId, Guid siteId, DateTimeOffset? from, DateTimeOffset? to, int page, int pageSize, string? q, CancellationToken cancellationToken)
        => Task.FromResult(new PagedResult<GateEditAuditItemDto>([], page, pageSize, 0));
    Task<VisitTabsCountsDto> GetTabCountsAsync(Guid clientId, Guid siteId, VisitSearchCriteria criteria, CancellationToken cancellationToken)
        => Task.FromResult(new VisitTabsCountsDto(0, 0, 0, new VisitExceptionsCountDto(0, 0, 0, 0, 0, 0, 0)));
    void InvalidateSiteCache(Guid clientId, Guid siteId) { }
    void Add(Visit visit);
    void AddAudit(VisitAudit audit) { }
}

