using CFS.Gate.Application.Abstractions.Persistence;
using CFS.Gate.Application.Common.Models;
using CFS.Gate.Application.Features.GatePasses.Queries.GetGatePasses;
using CFS.Gate.Domain.Entities;
using CFS.Gate.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace CFS.Gate.Infrastructure.Repositories;

public sealed class GatePassRepository(GateDbContext db) : IGatePassRepository
{
    public Task<GatePass?> GetByGatePassNumberAsync(Guid clientId, Guid siteId, string gatePassNumber, CancellationToken ct)
    {
        var normalized = gatePassNumber.Trim().ToUpperInvariant();
        return db.GatePasses
            .FirstOrDefaultAsync(x => x.ClientId == clientId && x.SiteId == siteId && x.GatePassNumber == normalized, ct);
    }

    public Task<GatePass?> GetByGatePassNumberAsync(string gatePassNumber, CancellationToken ct)
    {
        var normalized = gatePassNumber.Trim().ToUpperInvariant();
        return db.GatePasses
            .FirstOrDefaultAsync(x => x.GatePassNumber == normalized, ct);
    }

    public Task<GatePass?> FindActiveByContainerAsync(
        Guid clientId,
        Guid siteId,
        string containerNumber,
        string gateType,
        CancellationToken ct)
    {
        var normalizedContainer = new string(containerNumber.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
        var normalizedGateType = gateType.Trim().ToUpperInvariant();
        if (normalizedGateType is "IN" or "GATEIN") normalizedGateType = "GATE_IN";
        if (normalizedGateType is "OUT" or "GATEOUT") normalizedGateType = "GATE_OUT";

        return db.GatePasses
            .Where(x => x.ClientId == clientId &&
                        x.SiteId == siteId &&
                        x.ContainerNumber == normalizedContainer &&
                        x.GateType == normalizedGateType &&
                        (x.IsDeleted == null || x.IsDeleted == false) &&
                        x.Status != "GATEPASS_CANCELLED")
            .OrderByDescending(x => x.CreatedAt)
            .FirstOrDefaultAsync(ct);
    }

    public async Task<IReadOnlyList<GatePass>> GetActivePassesForSiteAsync(
        Guid clientId,
        Guid siteId,
        string gateType,
        CancellationToken ct)
    {
        var normalizedGateType = gateType.Trim().ToUpperInvariant();
        if (normalizedGateType is "IN" or "GATEIN") normalizedGateType = "GATE_IN";
        if (normalizedGateType is "OUT" or "GATEOUT") normalizedGateType = "GATE_OUT";

        return await db.GatePasses
            .Where(x => x.ClientId == clientId &&
                        x.SiteId == siteId &&
                        x.GateType == normalizedGateType &&
                        (x.IsDeleted == null || x.IsDeleted == false) &&
                        x.Status != "GATEPASS_CANCELLED")
            .OrderByDescending(x => x.CreatedAt)
            .ToListAsync(ct);
    }

    public async Task<PagedResult<GatePassListItemDto>> SearchAsync(
        Guid clientId,
        Guid siteId,
        GatePassSearchCriteria criteria,
        CancellationToken ct)
    {
        var query = db.GatePasses
            .AsNoTracking()
            .Where(x => x.ClientId == clientId && (x.IsDeleted == null || x.IsDeleted == false));

        if (siteId != Guid.Empty)
        {
            query = query.Where(x => x.SiteId == siteId || x.SiteId == Guid.Empty);
        }

        if (!string.IsNullOrWhiteSpace(criteria.Search))
        {
            var search = criteria.Search.Trim().ToUpperInvariant();
            query = query.Where(x =>
                x.ContainerNumber.Contains(search) ||
                x.GatePassNumber.Contains(search) ||
                (x.Sender != null && x.Sender.ToUpper().Contains(search)) ||
                (x.Receiver != null && x.Receiver.ToUpper().Contains(search)) ||
                (x.PartnerCode != null && x.PartnerCode.ToUpper().Contains(search)));
        }

        if (!string.IsNullOrWhiteSpace(criteria.ContainerNumber))
        {
            var cont = criteria.ContainerNumber.Trim().ToUpperInvariant();
            query = query.Where(x => x.ContainerNumber.Contains(cont));
        }

        if (!string.IsNullOrWhiteSpace(criteria.GatePassNumber))
        {
            var gp = criteria.GatePassNumber.Trim().ToUpperInvariant();
            query = query.Where(x => x.GatePassNumber.Contains(gp));
        }

        if (!string.IsNullOrWhiteSpace(criteria.GateType))
        {
            var gt = criteria.GateType.Trim().ToUpperInvariant();
            if (gt is "IN" or "GATEIN") gt = "GATE_IN";
            if (gt is "OUT" or "GATEOUT") gt = "GATE_OUT";
            query = query.Where(x => x.GateType == gt);
        }

        if (!string.IsNullOrWhiteSpace(criteria.Status))
        {
            var status = criteria.Status.Trim().ToUpperInvariant();
            query = query.Where(x => x.Status == status);
        }

        if (!string.IsNullOrWhiteSpace(criteria.ContainerType))
        {
            var ctType = criteria.ContainerType.Trim().ToUpperInvariant();
            query = query.Where(x => x.ContainerType != null && x.ContainerType.ToUpper() == ctType);
        }

        if (!string.IsNullOrWhiteSpace(criteria.MovementCategory))
        {
            var mc = criteria.MovementCategory.Trim().ToUpperInvariant();
            query = query.Where(x => x.MovementCategory != null && x.MovementCategory.ToUpper() == mc);
        }

        if (!string.IsNullOrWhiteSpace(criteria.SpecialHandling))
        {
            var sh = criteria.SpecialHandling.Trim().ToUpperInvariant();
            query = query.Where(x => x.SpecialHandling != null && x.SpecialHandling.ToUpper().Contains(sh));
        }

        if (criteria.From.HasValue)
        {
            query = query.Where(x => x.CreatedAt >= criteria.From.Value);
        }

        if (criteria.To.HasValue)
        {
            query = query.Where(x => x.CreatedAt <= criteria.To.Value);
        }

        var total = await query.CountAsync(ct);

        var sort = criteria.Sort?.Trim().ToLowerInvariant() ?? "created_desc";
        query = sort switch
        {
            "created_asc" => query.OrderBy(x => x.CreatedAt),
            "containerno_asc" => query.OrderBy(x => x.ContainerNumber),
            "containerno_desc" => query.OrderByDescending(x => x.ContainerNumber),
            "gatepassno_asc" => query.OrderBy(x => x.GatePassNumber),
            "gatepassno_desc" => query.OrderByDescending(x => x.GatePassNumber),
            _ => query.OrderByDescending(x => x.CreatedAt)
        };

        var page = criteria.Page > 0 ? criteria.Page : 1;
        var pageSize = criteria.PageSize > 0 ? criteria.PageSize : 10;

        var items = await query
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new GatePassListItemDto(
                x.Id,
                x.GatePassNumber,
                x.ContainerNumber,
                x.ContainerSize,
                x.CargoStatus,
                x.CycleType,
                x.GateType,
                x.Status,
                x.ContainerType,
                x.MovementCategory,
                x.SpecialHandling,
                x.PartnerCode,
                x.Sender,
                x.Receiver,
                x.CreatedAt,
                x.UpdatedAt))
            .ToListAsync(ct);

        return new PagedResult<GatePassListItemDto>(items, page, pageSize, total);
    }

    public void Add(GatePass gatePass) =>
        db.GatePasses.Add(gatePass);

    public void Remove(GatePass gatePass) =>
        db.GatePasses.Remove(gatePass);
}
