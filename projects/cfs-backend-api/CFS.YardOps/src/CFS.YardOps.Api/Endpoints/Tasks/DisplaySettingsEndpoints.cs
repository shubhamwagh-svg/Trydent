using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using CFS.YardOps.Api.Endpoints.DisplaySettings;
using CFS.YardOps.Application.Common;
using CFS.YardOps.Application.DisplaySettings;
using FastEndpoints;

namespace CFS.YardOps.Api.Endpoints.Tasks;

public sealed class SaveDisplaySettingsRequest
{
    public object? Hidden { get; set; }
    public List<string>? Columns { get; set; }
    public List<string>? VisibleCards { get; set; }
    public List<string>? Cards { get; set; }
    public Dictionary<string, string>? Filters { get; set; }
    public string? SavedAt { get; set; }
}

public sealed class GetDisplaySettingsEndpoint(IDisplaySettingsService service) : EndpointWithoutRequest<object>
{
    public override void Configure()
    {
        Get("api/tasks/display-settings");
        Tags("Tasks");
        Summary(s =>
        {
            s.Summary = "Get user task display settings (alias of /api/display-settings/tasks)";
            s.Description = "Returns saved task screen preferences (hidden, columns, visibleCards, savedAt, updatedAt) for the current signed-in user.";
        });
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var userId = DisplaySettingsHttpHelper.TryGetAuthenticatedUserId(HttpContext.User);
        if (userId is null)
        {
            await Send.UnauthorizedAsync(ct);
            return;
        }

        var dto = await service.GetAsync(userId, DisplaySettingsModules.Tasks, ct);
        await Send.OkAsync(FormatLegacyResponse(dto), ct);
    }

    internal static object FormatLegacyResponse(DisplaySettingsDto dto)
    {
        if (!dto.Settings.HasValue)
        {
            return new
            {
                module = dto.Module,
                settings = (object?)null,
                savedAt = (string?)null,
                updatedAt = (string?)null
            };
        }

        if (dto.Settings.Value.ValueKind == JsonValueKind.Object)
        {
            var obj = JsonNode.Parse(dto.Settings.Value.GetRawText()) as JsonObject ?? new JsonObject();
            obj["savedAt"] = dto.SavedAt;
            obj["updatedAt"] = dto.UpdatedAt;
            return obj;
        }

        return dto;
    }
}

public sealed class PutDisplaySettingsEndpoint(IDisplaySettingsService service) : EndpointWithoutRequest<object>
{
    public override void Configure()
    {
        Put("api/tasks/display-settings");
        Tags("Tasks");
        Summary(s =>
        {
            s.Summary = "Save user task display settings (alias of /api/display-settings/tasks)";
            s.Description = "Persists task screen preferences (preserving hidden, columns, visibleCards, unknown fields, and savedAt) for the current signed-in user across devices.";
            s.ExampleRequest = new SaveDisplaySettingsRequest
            {
                Columns = ["type", "priority", "status"],
                VisibleCards = ["kpis", "byType"],
                SavedAt = "2026-12-09T10:15:00.000Z"
            };
        });
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var userId = DisplaySettingsHttpHelper.TryGetAuthenticatedUserId(HttpContext.User);
        if (userId is null)
        {
            await Send.UnauthorizedAsync(ct);
            return;
        }

        using var doc = await DisplaySettingsHttpHelper.ReadJsonObjectBodyAsync(HttpContext.Request, ct);
        var root = doc.RootElement;

        // If client already sends the new { settings, savedAt } envelope on this alias route, handle it directly.
        if (DisplaySettingsHttpHelper.TryGetPropertyIgnoreCase(root, "settings", out _))
        {
            var (settings, savedAt) = DisplaySettingsHttpHelper.ParseModulePutPayload(root);
            var envelopeSaved = await service.SaveAsync(userId, DisplaySettingsModules.Tasks, settings, savedAt, ct);
            await Send.OkAsync(envelopeSaved, ct);
            return;
        }

        // Legacy Task payload: { hidden, columns, visibleCards, savedAt, ... }
        DateTimeOffset? legacySavedAt = null;
        var clone = JsonNode.Parse(root.GetRawText()) as JsonObject ?? new JsonObject();
        var savedAtKey = clone.Select(kvp => kvp.Key).FirstOrDefault(k => string.Equals(k, "savedAt", StringComparison.OrdinalIgnoreCase));
        if (savedAtKey is not null)
        {
            var savedAtNode = clone[savedAtKey];
            if (savedAtNode is not null)
            {
                var rawSavedAt = savedAtNode.GetValueKind() == JsonValueKind.String ? savedAtNode.GetValue<string>() : null;
                if (rawSavedAt is null ||
                    !DateTimeOffset.TryParse(rawSavedAt, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed))
                {
                    throw new BadRequestException("The 'savedAt' field must be a valid ISO 8601 timestamp.");
                }
                legacySavedAt = parsed.ToUniversalTime();
            }
            clone.Remove(savedAtKey);
        }

        using var settingsDoc = JsonDocument.Parse(clone.ToJsonString());
        var saved = await service.SaveAsync(userId, DisplaySettingsModules.Tasks, settingsDoc.RootElement, legacySavedAt, ct);
        await Send.OkAsync(GetDisplaySettingsEndpoint.FormatLegacyResponse(saved), ct);
    }
}
