using CFS.Alerts.Application.Abstractions;
using CFS.Alerts.Application.Alerts;
using CFS.Alerts.Domain.Catalog;
using CFS.Alerts.Domain.Entities;
using CFS.Alerts.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace CFS.Alerts.Application.Evaluation;

public sealed record EffectiveAlertRule(
    AlertDefinition Definition,
    AlertLevel Level,
    bool Enabled,
    double? ThresholdValue,
    string? ThresholdUnit,
    int ResponseTimeMinutes,
    string EscalateTo,
    IReadOnlyList<string> Channels,
    IReadOnlyList<string> Recipients,
    string SystemAction,
    bool NotifyRoles = false);

public interface IAlertRuleResolver
{
    Task<EffectiveAlertRule> ResolveRuleAsync(Guid clientId, Guid siteId, string code, CancellationToken ct = default);
    Task<IReadOnlyDictionary<string, EffectiveAlertRule>> ResolveAllRulesAsync(Guid clientId, Guid siteId, CancellationToken ct = default);
    Task<SiteAlertSettings> GetOrDefaultSettingsAsync(Guid clientId, Guid siteId, CancellationToken ct = default);
}

public sealed class AlertRuleResolver(IAlertsDbContext db) : IAlertRuleResolver
{
    public async Task<EffectiveAlertRule> ResolveRuleAsync(Guid clientId, Guid siteId, string code, CancellationToken ct = default)
    {
        var def = AlertCatalog.GetRequired(code);
        var cfg = await db.AlertRules
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.ClientId == clientId && x.SiteId == siteId && x.Code == def.Code, ct);

        return Merge(def, cfg);
    }

    public async Task<IReadOnlyDictionary<string, EffectiveAlertRule>> ResolveAllRulesAsync(Guid clientId, Guid siteId, CancellationToken ct = default)
    {
        var overrides = await db.AlertRules
            .AsNoTracking()
            .Where(x => x.ClientId == clientId && x.SiteId == siteId)
            .ToDictionaryAsync(x => x.Code, StringComparer.OrdinalIgnoreCase, ct);

        var map = new Dictionary<string, EffectiveAlertRule>(AlertCatalog.All.Count, StringComparer.OrdinalIgnoreCase);
        foreach (var def in AlertCatalog.All)
        {
            overrides.TryGetValue(def.Code, out var cfg);
            map[def.Code] = Merge(def, cfg);
        }

        return map;
    }

    public async Task<SiteAlertSettings> GetOrDefaultSettingsAsync(Guid clientId, Guid siteId, CancellationToken ct = default)
    {
        var existing = await db.SiteAlertSettings
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.ClientId == clientId && x.SiteId == siteId, ct);

        return existing ?? new SiteAlertSettings
        {
            ClientId = clientId,
            SiteId = siteId
        };
    }

    private static EffectiveAlertRule Merge(AlertDefinition def, AlertRuleConfig? cfg)
    {
        var level = cfg?.Level ?? def.DefaultLevel;
        var channels = cfg is not null
            ? AlertMapper.DeserializeStringList(cfg.ChannelsJson)
            : AlertCatalog.DefaultChannels(level);

        if (channels.Count == 0)
        {
            channels = AlertCatalog.DefaultChannels(level);
        }

        return new EffectiveAlertRule(
            Definition: def,
            Level: level,
            Enabled: cfg?.Enabled ?? true,
            ThresholdValue: cfg?.ThresholdValue ?? def.DefaultThreshold,
            ThresholdUnit: cfg?.ThresholdUnit ?? def.ThresholdUnit,
            ResponseTimeMinutes: cfg?.ResponseTimeMinutes > 0
                ? cfg.ResponseTimeMinutes
                : AlertCatalog.DefaultResponseMinutes(level),
            EscalateTo: !string.IsNullOrWhiteSpace(cfg?.EscalateTo)
                ? cfg.EscalateTo
                : AlertCatalog.DefaultEscalationTarget(level),
            Channels: channels,
            Recipients: cfg is not null ? AlertMapper.DeserializeStringList(cfg.RecipientsJson) : [],
            SystemAction: !string.IsNullOrWhiteSpace(cfg?.SystemAction) ? cfg.SystemAction : def.SystemAction,
            NotifyRoles: cfg?.NotifyRoles ?? false);
    }
}
