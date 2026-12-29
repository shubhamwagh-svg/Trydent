using CFS.Gate.Application.Common.Models;
using CFS.Gate.Application.Features.GatePasses.Queries.GetGatePasses;
using CFS.Gate.Domain.Entities;

namespace CFS.Gate.Application.Abstractions.Persistence;

public interface IGatePassRepository
{
    Task<GatePass?> GetByGatePassNumberAsync(Guid clientId, Guid siteId, string gatePassNumber, CancellationToken ct);
    Task<GatePass?> GetByGatePassNumberAsync(string gatePassNumber, CancellationToken ct);
    Task<GatePass?> FindActiveByContainerAsync(Guid clientId, Guid siteId, string containerNumber, string gateType, CancellationToken ct);
    Task<IReadOnlyList<GatePass>> GetActivePassesForSiteAsync(Guid clientId, Guid siteId, string gateType, CancellationToken ct);
    Task<PagedResult<GatePassListItemDto>> SearchAsync(Guid clientId, Guid siteId, GatePassSearchCriteria criteria, CancellationToken ct);
    void Add(GatePass gatePass);
    void Remove(GatePass gatePass);
}
