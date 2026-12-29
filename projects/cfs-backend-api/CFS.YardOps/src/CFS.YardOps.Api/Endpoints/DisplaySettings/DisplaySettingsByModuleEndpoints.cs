using System.Globalization;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using CFS.YardOps.Application.Common;
using CFS.YardOps.Application.DisplaySettings;
using FastEndpoints;

namespace CFS.YardOps.Api.Endpoints.DisplaySettings;

public sealed class DisplaySettingsModuleRequest
{
    public string Module { get; set; } = string.Empty;
}

public sealed class PutDisplaySettingsBodyRequest
{
    public JsonElement Settings { get; set; }
    public JsonElement SavedAt { get; set; }
}

internal static class DisplaySettingsHttpHelper
{
    public static string? TryGetAuthenticatedUserId(ClaimsPrincipal? user)
    {
        if (user?.Identity?.IsAuthenticated != true)
        {
            return null;
        }

        string[] claimNames = [ClaimTypes.NameIdentifier, "sub", "user_id", "oid"];
        foreach (var name in claimNames)
        {
            var value = user.FindFirst(name)?.Value;
            if (!string.IsNullOrWhiteSpace(value))
            {
                var trimmed = value.Trim();
                return Guid.TryParse(trimmed, out var guid) ? guid.ToString("D") : trimmed;
            }
        }

        return null;
    }

    public static async Task<JsonDocument> ReadJsonObjectBodyAsync(HttpRequest request, CancellationToken ct)
    {
        if (request.Body.CanSeek)
        {
            request.Body.Position = 0;
        }

        string rawBody;
        using (var reader = new StreamReader(request.Body, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, leaveOpen: true))
        {
            rawBody = await reader.ReadToEndAsync(ct);
        }

        if (string.IsNullOrWhiteSpace(rawBody))
        {
            throw new BadRequestException("Request body must be a valid JSON object.");
        }

        if (Encoding.UTF8.GetByteCount(rawBody) > DisplaySettingsService.MaxSettingsBytes * 4)
        {
            throw new BadRequestException($"Request body exceeds the maximum allowed size ({DisplaySettingsService.MaxSettingsBytes / 1024} KB settings limit).");
        }

        try
        {
            var doc = JsonDocument.Parse(rawBody);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                doc.Dispose();
                throw new BadRequestException("Request body must be a JSON object.");
            }
            return doc;
        }
        catch (JsonException)
        {
            throw new BadRequestException("Request body contains invalid JSON.");
        }
    }

    public static (JsonElement Settings, DateTimeOffset? SavedAt) ParseModulePutPayload(JsonElement root)
    {
        if (!TryGetPropertyIgnoreCase(root, "settings", out var settingsElement))
        {
            throw new BadRequestException("The 'settings' field is required.");
        }

        DateTimeOffset? savedAt = null;
        if (TryGetPropertyIgnoreCase(root, "savedAt", out var savedAtElement) &&
            savedAtElement.ValueKind != JsonValueKind.Null &&
            savedAtElement.ValueKind != JsonValueKind.Undefined)
        {
            if (savedAtElement.ValueKind != JsonValueKind.String ||
                !DateTimeOffset.TryParse(
                    savedAtElement.GetString(),
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.RoundtripKind,
                    out var parsed))
            {
                throw new BadRequestException("The 'savedAt' field must be a valid ISO 8601 timestamp.");
            }

            savedAt = parsed.ToUniversalTime();
        }

        return (settingsElement, savedAt);
    }

    public static bool TryGetPropertyIgnoreCase(JsonElement obj, string propertyName, out JsonElement value)
    {
        if (obj.TryGetProperty(propertyName, out value))
        {
            return true;
        }

        foreach (var prop in obj.EnumerateObject())
        {
            if (string.Equals(prop.Name, propertyName, StringComparison.OrdinalIgnoreCase))
            {
                value = prop.Value;
                return true;
            }
        }

        value = default;
        return false;
    }
}

public sealed class GetDisplaySettingsByModuleEndpoint(IDisplaySettingsService service)
    : Endpoint<DisplaySettingsModuleRequest, DisplaySettingsDto>
{
    public override void Configure()
    {
        Get("api/display-settings/{module}");
        Tags("Tasks");
        Summary(s =>
        {
            s.Summary = "Get per-user display settings for a module";
            s.Description = "Returns the signed-in user's saved opaque display settings for yard-map, tasks, or operator. Returns settings: null if nothing has been saved yet.";
        });
    }

    public override async Task HandleAsync(DisplaySettingsModuleRequest req, CancellationToken ct)
    {
        var userId = DisplaySettingsHttpHelper.TryGetAuthenticatedUserId(HttpContext.User);
        if (userId is null)
        {
            await Send.UnauthorizedAsync(ct);
            return;
        }

        var result = await service.GetAsync(userId, req.Module, ct);
        await Send.OkAsync(result, ct);
    }
}

public sealed class PutDisplaySettingsByModuleEndpoint(IDisplaySettingsService service)
    : Endpoint<PutDisplaySettingsBodyRequest, DisplaySettingsDto>
{
    public override void Configure()
    {
        Put("api/display-settings/{module}");
        Tags("Tasks");
        Summary(s =>
        {
            s.Summary = "Save (replace) per-user display settings for a module";
            s.Description = "Replaces the signed-in user's display settings for yard-map, tasks, or operator. Preserves opaque JSON unchanged and enforces a 16 KB limit on settings.";
            s.Params["module"] = "Target UI module: yard-map, tasks, or operator.";
            s.ExampleRequest = JsonSerializer.Deserialize<PutDisplaySettingsBodyRequest>("""
            {
              "settings": { "hidden": { "columns": ["created", "updated"], "visuals": [] } },
              "savedAt": "2026-12-09T10:15:00.000Z"
            }
            """);
        });
    }

    public override async Task HandleAsync(PutDisplaySettingsBodyRequest req, CancellationToken ct)
    {
        var userId = DisplaySettingsHttpHelper.TryGetAuthenticatedUserId(HttpContext.User);
        if (userId is null)
        {
            await Send.UnauthorizedAsync(ct);
            return;
        }

        var module = HttpContext.Request.RouteValues["module"]?.ToString() ?? string.Empty;
        DisplaySettingsModules.NormalizeOrThrow(module);

        if (req.Settings.ValueKind == JsonValueKind.Undefined)
        {
            throw new BadRequestException("The 'settings' field is required.");
        }

        DateTimeOffset? savedAt = null;
        if (req.SavedAt.ValueKind != JsonValueKind.Undefined && req.SavedAt.ValueKind != JsonValueKind.Null)
        {
            if (req.SavedAt.ValueKind != JsonValueKind.String ||
                !DateTimeOffset.TryParse(
                    req.SavedAt.GetString(),
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.RoundtripKind,
                    out var parsed))
            {
                throw new BadRequestException("The 'savedAt' field must be a valid ISO 8601 timestamp.");
            }

            savedAt = parsed.ToUniversalTime();
        }

        var saved = await service.SaveAsync(userId, module, req.Settings, savedAt, ct);
        await Send.OkAsync(saved, ct);
    }
}
