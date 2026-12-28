using System.Text.Json;
using CFS.Gate.Application.Abstractions.Persistence;
using CFS.Gate.Application.Common.Exceptions;
using CFS.Gate.Application.Inventory.HighRisk;
using CFS.Gate.Domain.Entities.Inventory;
using CFS.Gate.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace CFS.Gate.Infrastructure.Repositories;

public sealed class HighRiskContainerRepository(GateDbContext db) : IHighRiskContainerRepository
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public async Task<HighRiskListResponseDto> ListAsync(
        Guid siteId,
        string? query,
        string? category,
        DateTimeOffset? from,
        DateTimeOffset? to,
        bool includeInactive,
        int page,
        int pageSize,
        CancellationToken ct)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 200);

        var siteRows = await db.HighRiskContainers.AsNoTracking()
            .Where(x => x.SiteId == siteId)
            .OrderByDescending(x => x.UpdatedAt)
            .ToListAsync(ct);

        var activeRows = siteRows.Where(x => x.IsActive).ToList();
        var distinctRecipients = activeRows
            .SelectMany(x => DeserializeEmails(x.EmailsJson))
            .Where(e => !string.IsNullOrWhiteSpace(e))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count();

        var counts = new HighRiskCountsDto(
            Total: activeRows.Count,
            Expensive: activeRows.Count(x => string.Equals(x.Category, "Expensive Material", StringComparison.OrdinalIgnoreCase)),
            Customer: activeRows.Count(x => string.Equals(x.Category, "Specific Customer", StringComparison.OrdinalIgnoreCase)),
            Recipients: distinctRecipients);

        IEnumerable<HighRiskContainer> filtered = siteRows;
        if (!includeInactive)
        {
            filtered = filtered.Where(x => x.IsActive);
        }

        if (!string.IsNullOrWhiteSpace(category))
        {
            var cat = category.Trim();
            filtered = filtered.Where(x => string.Equals(x.Category, cat, StringComparison.OrdinalIgnoreCase));
        }

        if (from.HasValue)
        {
            var fromUtc = from.Value.ToUniversalTime();
            filtered = filtered.Where(x => x.CreatedAt >= fromUtc);
        }

        if (to.HasValue)
        {
            var toUtc = to.Value.ToUniversalTime();
            filtered = filtered.Where(x => x.CreatedAt <= toUtc);
        }

        if (!string.IsNullOrWhiteSpace(query))
        {
            var qTrim = query.Trim();
            var qNorm = HighRiskConstants.NormalizeContainerNo(qTrim);
            filtered = filtered.Where(x =>
                (!string.IsNullOrEmpty(qNorm) && x.ContainerNo.Contains(qNorm, StringComparison.OrdinalIgnoreCase))
                || (!string.IsNullOrEmpty(x.Subject) && x.Subject.Contains(qTrim, StringComparison.OrdinalIgnoreCase))
                || (!string.IsNullOrEmpty(x.Notes) && x.Notes.Contains(qTrim, StringComparison.OrdinalIgnoreCase))
                || x.EmailsJson.Contains(qTrim, StringComparison.OrdinalIgnoreCase));
        }

        var matchedList = filtered.ToList();
        var totalCount = matchedList.Count;
        var pageItems = matchedList
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToList();

        var ids = pageItems.Select(x => x.Id).ToHashSet();
        var logsByHighRiskId = ids.Count == 0
            ? new Dictionary<Guid, List<HighRiskContainerLog>>()
            : (await db.HighRiskContainerLogs.AsNoTracking()
                    .Where(l => ids.Contains(l.HighRiskId))
                    .OrderByDescending(l => l.CreatedAt)
                    .ToListAsync(ct))
                .GroupBy(l => l.HighRiskId)
                .ToDictionary(g => g.Key, g => g.Take(10).ToList());

        var dtoItems = pageItems
            .Select(x => MapToDto(
                x,
                logsByHighRiskId.TryGetValue(x.Id, out var logs) ? logs : []))
            .ToList();

        return new HighRiskListResponseDto(dtoItems, page, pageSize, totalCount, counts);
    }

    public async Task<HighRiskContainerDto?> GetByContainerNoAsync(
        Guid siteId,
        string containerNo,
        bool includeInactive,
        CancellationToken ct)
    {
        var normNo = HighRiskConstants.NormalizeContainerNo(containerNo);
        if (string.IsNullOrWhiteSpace(normNo))
        {
            return null;
        }

        var entity = await db.HighRiskContainers.AsNoTracking()
            .FirstOrDefaultAsync(x => x.SiteId == siteId && x.ContainerNo == normNo, ct);

        if (entity is null || (!includeInactive && !entity.IsActive))
        {
            return null;
        }

        var logs = await db.HighRiskContainerLogs.AsNoTracking()
            .Where(l => l.HighRiskId == entity.Id)
            .OrderByDescending(l => l.CreatedAt)
            .Take(100)
            .ToListAsync(ct);

        return MapToDto(entity, logs);
    }

    public async Task<HighRiskLookupResponseDto> GetLookupAsync(Guid siteId, CancellationToken ct)
    {
        var items = await db.HighRiskContainers.AsNoTracking()
            .Where(x => x.SiteId == siteId && x.IsActive)
            .OrderBy(x => x.ContainerNo)
            .Select(x => new HighRiskLookupItemDto(x.ContainerNo, x.Category))
            .ToListAsync(ct);

        return new HighRiskLookupResponseDto(items);
    }

    public async Task<HighRiskContainerDto> AddAsync(
        Guid clientId,
        Guid siteId,
        string containerNo,
        string category,
        string? subject,
        IReadOnlyList<string> emails,
        string? notes,
        string actor,
        CancellationToken ct)
    {
        var normNo = HighRiskConstants.NormalizeContainerNo(containerNo);
        var validEmails = HighRiskConstants.ValidateAndNormalizeEmails(emails);
        var validCategory = HighRiskConstants.ValidateAndNormalizeCategory(category);
        var validSubject = HighRiskConstants.ValidateAndNormalizeSubject(subject);
        var validNotes = HighRiskConstants.ValidateAndNormalizeNotes(notes);
        var emailsJson = JsonSerializer.Serialize(validEmails, JsonOptions);
        var now = DateTimeOffset.UtcNow;

        var existing = await db.HighRiskContainers
            .FirstOrDefaultAsync(x => x.SiteId == siteId && x.ContainerNo == normNo, ct);

        HighRiskContainer entity;
        if (existing is not null)
        {
            if (existing.IsActive)
            {
                throw new ConflictException($"Container '{normNo}' is already flagged as High Risk.");
            }

            existing.Reactivate(clientId, validCategory, validSubject, emailsJson, validNotes, actor, now);
            entity = existing;
        }
        else
        {
            entity = HighRiskContainer.Create(
                clientId,
                siteId,
                normNo,
                validCategory,
                validSubject,
                emailsJson,
                validNotes,
                actor,
                now);
            await db.HighRiskContainers.AddAsync(entity, ct);
        }

        var detailSubject = string.IsNullOrWhiteSpace(validSubject) ? string.Empty : $" ({validSubject})";
        var logDetails = $"{validCategory}{detailSubject} · Alerts: {string.Join(", ", validEmails)}";
        var log = HighRiskContainerLog.Create(
            entity.Id,
            siteId,
            normNo,
            HighRiskConstants.ActionAdded,
            eventType: null,
            actor,
            logDetails,
            mailSent: null,
            now);

        await db.HighRiskContainerLogs.AddAsync(log, ct);
        await db.SaveChangesAsync(ct);

        var logs = await db.HighRiskContainerLogs.AsNoTracking()
            .Where(l => l.HighRiskId == entity.Id)
            .OrderByDescending(l => l.CreatedAt)
            .ToListAsync(ct);

        return MapToDto(entity, logs);
    }

    public async Task<HighRiskContainerDto> UpdateAsync(
        Guid clientId,
        Guid siteId,
        string containerNo,
        string category,
        string? subject,
        IReadOnlyList<string> emails,
        string? notes,
        string actor,
        CancellationToken ct)
    {
        var normNo = HighRiskConstants.NormalizeContainerNo(containerNo);
        var entity = await db.HighRiskContainers
            .FirstOrDefaultAsync(x => x.SiteId == siteId && x.ContainerNo == normNo && x.IsActive, ct)
            ?? throw new NotFoundException($"Container '{normNo}' is not in the active High Risk list.");

        var validEmails = HighRiskConstants.ValidateAndNormalizeEmails(emails);
        var validCategory = HighRiskConstants.ValidateAndNormalizeCategory(category);
        var validSubject = HighRiskConstants.ValidateAndNormalizeSubject(subject);
        var validNotes = HighRiskConstants.ValidateAndNormalizeNotes(notes);
        var prevEmails = DeserializeEmails(entity.EmailsJson);

        var changes = new List<string>();
        if (!string.Equals(entity.Category, validCategory, StringComparison.Ordinal))
        {
            changes.Add($"Category: {entity.Category} → {validCategory}");
        }
        if (!string.Equals(entity.Subject ?? string.Empty, validSubject ?? string.Empty, StringComparison.Ordinal))
        {
            changes.Add($"Subject: {entity.Subject ?? "(none)"} → {validSubject ?? "(none)"}");
        }
        if (!prevEmails.OrderBy(e => e, StringComparer.OrdinalIgnoreCase)
            .SequenceEqual(validEmails.OrderBy(e => e, StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase))
        {
            changes.Add($"Alert emails: {string.Join(", ", validEmails)}");
        }
        if (!string.Equals(entity.Notes ?? string.Empty, validNotes ?? string.Empty, StringComparison.Ordinal))
        {
            changes.Add("Notes updated");
        }

        var now = DateTimeOffset.UtcNow;
        var emailsJson = JsonSerializer.Serialize(validEmails, JsonOptions);
        entity.UpdateDetails(clientId, validCategory, validSubject, emailsJson, validNotes, now);

        var details = changes.Count > 0 ? string.Join(" · ", changes) : "Updated high risk details";
        var log = HighRiskContainerLog.Create(
            entity.Id,
            siteId,
            normNo,
            HighRiskConstants.ActionUpdated,
            eventType: null,
            actor,
            details,
            mailSent: null,
            now);

        await db.HighRiskContainerLogs.AddAsync(log, ct);
        await db.SaveChangesAsync(ct);

        var logs = await db.HighRiskContainerLogs.AsNoTracking()
            .Where(l => l.HighRiskId == entity.Id)
            .OrderByDescending(l => l.CreatedAt)
            .ToListAsync(ct);

        return MapToDto(entity, logs);
    }

    public async Task RemoveAsync(Guid siteId, string containerNo, string actor, CancellationToken ct)
    {
        var normNo = HighRiskConstants.NormalizeContainerNo(containerNo);
        var entity = await db.HighRiskContainers
            .FirstOrDefaultAsync(x => x.SiteId == siteId && x.ContainerNo == normNo && x.IsActive, ct)
            ?? throw new NotFoundException($"Container '{normNo}' is not in the active High Risk list.");

        var now = DateTimeOffset.UtcNow;
        entity.SoftRemove(actor, now);

        var log = HighRiskContainerLog.Create(
            entity.Id,
            siteId,
            normNo,
            HighRiskConstants.ActionRemoved,
            eventType: null,
            actor,
            $"Removed from High Risk ({entity.Category})",
            mailSent: null,
            now);

        await db.HighRiskContainerLogs.AddAsync(log, ct);
        await db.SaveChangesAsync(ct);
    }

    public async Task<HighRiskLogsResponseDto> GetContainerLogsAsync(
        Guid siteId,
        string containerNo,
        int page,
        int pageSize,
        CancellationToken ct)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 200);

        var normNo = HighRiskConstants.NormalizeContainerNo(containerNo);
        var query = db.HighRiskContainerLogs.AsNoTracking()
            .Where(l => l.SiteId == siteId && l.ContainerNo == normNo);

        var totalCount = await query.CountAsync(ct);
        var rows = await query
            .OrderByDescending(l => l.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        var items = rows.Select(MapLogToDto).ToList();
        return new HighRiskLogsResponseDto(items, page, pageSize, totalCount);
    }

    public async Task<HighRiskAlertDeliveriesResponseDto> GetAlertDeliveriesAsync(
        Guid siteId,
        string? containerNo,
        string? status,
        DateTimeOffset? from,
        DateTimeOffset? to,
        int page,
        int pageSize,
        CancellationToken ct)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 200);

        var query = db.HighRiskAlertDeliveries.AsNoTracking()
            .Where(d => d.SiteId == siteId);

        if (!string.IsNullOrWhiteSpace(containerNo))
        {
            var normNo = HighRiskConstants.NormalizeContainerNo(containerNo);
            query = query.Where(d => d.ContainerNo == normNo);
        }

        if (!string.IsNullOrWhiteSpace(status))
        {
            var normStatus = status.Trim().ToUpperInvariant();
            query = query.Where(d => d.Status == normStatus);
        }

        if (from.HasValue)
        {
            var fromUtc = from.Value.ToUniversalTime();
            query = query.Where(d => d.EventAt >= fromUtc);
        }

        if (to.HasValue)
        {
            var toUtc = to.Value.ToUniversalTime();
            query = query.Where(d => d.EventAt <= toUtc);
        }

        var totalCount = await query.CountAsync(ct);
        var rows = await query
            .OrderByDescending(d => d.EventAt)
            .ThenByDescending(d => d.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        var items = rows.Select(d =>
        {
            IReadOnlyList<HighRiskRecipientOutcomeDto> recipients;
            try
            {
                recipients = JsonSerializer.Deserialize<List<HighRiskRecipientOutcomeDto>>(d.RecipientsJson, JsonOptions) ?? [];
            }
            catch (JsonException)
            {
                recipients = [];
            }

            var mailSent = string.Equals(d.Status, HighRiskConstants.DeliverySent, StringComparison.OrdinalIgnoreCase)
                || string.Equals(d.Status, HighRiskConstants.DeliveryPartial, StringComparison.OrdinalIgnoreCase);

            return new HighRiskAlertDeliveryItemDto(
                d.Id.ToString("D"),
                d.ContainerNo,
                d.EventType,
                d.EventAt,
                d.Status,
                mailSent,
                recipients,
                d.ErrorMessage);
        }).ToList();

        return new HighRiskAlertDeliveriesResponseDto(items, page, pageSize, totalCount);
    }

    public async Task<IReadOnlyDictionary<string, string>> GetActiveFlagsForContainersAsync(
        Guid siteId,
        IReadOnlyCollection<string> normalizedContainerNos,
        CancellationToken ct)
    {
        if (siteId == Guid.Empty || normalizedContainerNos.Count == 0)
        {
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        var set = normalizedContainerNos
            .Select(HighRiskConstants.NormalizeContainerNo)
            .Where(x => !string.IsNullOrEmpty(x))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (set.Length == 0)
        {
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        var rows = await db.HighRiskContainers.AsNoTracking()
            .Where(x => x.SiteId == siteId && x.IsActive && set.Contains(x.ContainerNo))
            .Select(x => new { x.ContainerNo, x.Category })
            .ToListAsync(ct);

        return rows.ToDictionary(x => x.ContainerNo, x => x.Category, StringComparer.OrdinalIgnoreCase);
    }

    public Task<HighRiskContainer?> GetActiveEntityAsync(Guid siteId, string containerNo, CancellationToken ct)
    {
        var normNo = HighRiskConstants.NormalizeContainerNo(containerNo);
        return db.HighRiskContainers.AsNoTracking()
            .FirstOrDefaultAsync(x => x.SiteId == siteId && x.ContainerNo == normNo && x.IsActive, ct);
    }

    public async Task RecordTriggerOutcomeAsync(
        Guid highRiskId,
        Guid siteId,
        string containerNo,
        string eventType,
        DateTimeOffset eventAt,
        string deliveryStatus,
        IReadOnlyList<HighRiskRecipientOutcomeDto> recipients,
        string? errorMessage,
        string logDetails,
        bool mailSent,
        CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var recipientsJson = JsonSerializer.Serialize(recipients, JsonOptions);

        var delivery = HighRiskAlertDelivery.Create(
            highRiskId,
            siteId,
            containerNo,
            eventType,
            eventAt,
            deliveryStatus,
            recipientsJson,
            errorMessage,
            now);

        var log = HighRiskContainerLog.Create(
            highRiskId,
            siteId,
            containerNo,
            HighRiskConstants.ActionAlertTriggered,
            eventType,
            "system",
            logDetails,
            mailSent,
            now);

        await db.HighRiskAlertDeliveries.AddAsync(delivery, ct);
        await db.HighRiskContainerLogs.AddAsync(log, ct);
        await db.SaveChangesAsync(ct);
    }

    private static HighRiskContainerDto MapToDto(HighRiskContainer entity, IReadOnlyList<HighRiskContainerLog> logs)
    {
        return new HighRiskContainerDto(
            entity.Id.ToString("D"),
            entity.ContainerNo,
            entity.Category,
            entity.Subject,
            DeserializeEmails(entity.EmailsJson),
            entity.Notes,
            entity.IsActive,
            entity.CreatedBy,
            entity.CreatedAt,
            entity.UpdatedAt,
            logs.Select(MapLogToDto).ToList());
    }

    private static HighRiskLogItemDto MapLogToDto(HighRiskContainerLog log)
    {
        return new HighRiskLogItemDto(
            log.Id.ToString("D"),
            log.CreatedAt,
            log.Action,
            log.PerformedBy,
            log.EventType,
            log.Details,
            log.MailSent);
    }

    private static IReadOnlyList<string> DeserializeEmails(string emailsJson)
    {
        if (string.IsNullOrWhiteSpace(emailsJson))
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize<List<string>>(emailsJson, JsonOptions) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
