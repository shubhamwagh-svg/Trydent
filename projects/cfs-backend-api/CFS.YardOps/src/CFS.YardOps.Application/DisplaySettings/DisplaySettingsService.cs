using System.Globalization;
using System.Text;
using System.Text.Json;
using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Common;
using CFS.YardOps.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CFS.YardOps.Application.DisplaySettings;

public static class DisplaySettingsModules
{
    public const string YardMap = "yard-map";
    public const string Tasks = "tasks";
    public const string Operator = "operator";

    private static readonly HashSet<string> Allowed = new(StringComparer.OrdinalIgnoreCase)
    {
        YardMap,
        Tasks,
        Operator
    };

    public static bool IsValid(string? module) =>
        !string.IsNullOrWhiteSpace(module) && Allowed.Contains(module.Trim());

    public static string NormalizeOrThrow(string? module)
    {
        if (string.IsNullOrWhiteSpace(module))
        {
            throw new BadRequestException("Display settings module is required. Allowed modules: yard-map, tasks, operator.");
        }

        var normalized = module.Trim().ToLowerInvariant();
        if (!Allowed.Contains(normalized))
        {
            throw new BadRequestException($"Unknown display settings module '{module}'. Allowed modules: yard-map, tasks, operator.");
        }

        return normalized;
    }
}

public sealed record DisplaySettingsDto(
    string Module,
    JsonElement? Settings,
    string? SavedAt,
    string? UpdatedAt);

public interface IDisplaySettingsService
{
    Task<DisplaySettingsDto> GetAsync(string userId, string module, CancellationToken ct);
    Task<DisplaySettingsDto> SaveAsync(string userId, string module, JsonElement settings, DateTimeOffset? savedAt, CancellationToken ct);
}

public sealed class DisplaySettingsService(IYardOpsDbContext db) : IDisplaySettingsService
{
    public const int MaxSettingsBytes = 16 * 1024;

    public async Task<DisplaySettingsDto> GetAsync(string userId, string module, CancellationToken ct)
    {
        var normalizedUserId = NormalizeUserIdOrThrow(userId);
        var normalizedModule = DisplaySettingsModules.NormalizeOrThrow(module);

        var entity = await db.DisplaySettings
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.UserId == normalizedUserId && x.Module == normalizedModule, ct);

        if (entity is null || string.IsNullOrWhiteSpace(entity.SettingsJson))
        {
            return new DisplaySettingsDto(normalizedModule, null, null, null);
        }

        JsonElement? parsedSettings = null;
        try
        {
            using var doc = JsonDocument.Parse(entity.SettingsJson);
            parsedSettings = doc.RootElement.Clone();
        }
        catch (JsonException)
        {
            parsedSettings = null;
        }

        return new DisplaySettingsDto(
            normalizedModule,
            parsedSettings,
            FormatUtc(entity.SavedAt),
            FormatUtc(entity.UpdatedAt));
    }

    public async Task<DisplaySettingsDto> SaveAsync(
        string userId,
        string module,
        JsonElement settings,
        DateTimeOffset? savedAt,
        CancellationToken ct)
    {
        var normalizedUserId = NormalizeUserIdOrThrow(userId);
        var normalizedModule = DisplaySettingsModules.NormalizeOrThrow(module);

        if (settings.ValueKind == JsonValueKind.Undefined)
        {
            throw new BadRequestException("The 'settings' field is required.");
        }

        var rawJson = settings.GetRawText();
        if (Encoding.UTF8.GetByteCount(rawJson) > MaxSettingsBytes)
        {
            throw new BadRequestException($"Display settings payload exceeds the {MaxSettingsBytes / 1024} KB limit.");
        }

        var now = DateTimeOffset.UtcNow;
        var savedAtUtc = savedAt?.ToUniversalTime();

        var existing = await db.DisplaySettings
            .FirstOrDefaultAsync(x => x.UserId == normalizedUserId && x.Module == normalizedModule, ct);

        if (existing is not null)
        {
            existing.SettingsJson = rawJson;
            existing.SavedAt = savedAtUtc;
            existing.UpdatedAt = now;
        }
        else
        {
            await db.DisplaySettings.AddAsync(new UserDisplaySettings
            {
                Id = Guid.NewGuid(),
                UserId = normalizedUserId,
                Module = normalizedModule,
                SettingsJson = rawJson,
                SavedAt = savedAtUtc,
                UpdatedAt = now
            }, ct);
        }

        await db.SaveChangesAsync(ct);

        using var doc = JsonDocument.Parse(rawJson);
        return new DisplaySettingsDto(
            normalizedModule,
            doc.RootElement.Clone(),
            FormatUtc(savedAtUtc),
            FormatUtc(now));
    }

    internal static string? FormatUtc(DateTimeOffset? value) =>
        value?.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

    private static string NormalizeUserIdOrThrow(string userId)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            throw new BadRequestException("Authenticated user id is required.");
        }

        var trimmed = userId.Trim();
        return Guid.TryParse(trimmed, out var guid) ? guid.ToString("D") : trimmed;
    }
}
