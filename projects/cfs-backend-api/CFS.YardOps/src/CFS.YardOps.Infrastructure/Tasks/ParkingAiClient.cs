using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using CFS.YardOps.Application.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CFS.YardOps.Infrastructure.Tasks;

/// <summary>
/// Resilient HTTP client for CFS.ParkingAI <c>/api/v2/planning/locations/recommend</c>.
/// Never throws on AI downtime/422 so Gate-In auto-task creation stays non-blocking.
/// </summary>
public sealed class ParkingAiClient : IParkingAiClient
{
    private static readonly SocketsHttpHandler SharedHttpHandler = new()
    {
        PooledConnectionLifetime = TimeSpan.FromMinutes(5)
    };

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly ParkingAiOptions _options;
    private readonly ILogger<ParkingAiClient> _logger;
    private readonly HttpClient _httpClient;
    private readonly string? _baseUrl;
    private readonly TimeSpan _timeout;

    public ParkingAiClient(
        IOptions<ParkingAiOptions> options,
        ILogger<ParkingAiClient> logger)
        : this(options, logger, new HttpClient(SharedHttpHandler, disposeHandler: false))
    {
    }

    internal ParkingAiClient(
        IOptions<ParkingAiOptions> options,
        ILogger<ParkingAiClient> logger,
        HttpClient httpClient)
    {
        _options = options?.Value ?? throw new ArgumentNullException(nameof(options));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));

        _baseUrl = string.IsNullOrWhiteSpace(_options.BaseUrl)
            ? null
            : _options.BaseUrl.Trim().TrimEnd('/');

        var timeoutMs = _options.TimeoutMs > 0
            ? Math.Clamp(_options.TimeoutMs, 500, 15000)
            : 3000;
        _timeout = TimeSpan.FromMilliseconds(timeoutMs);
    }

    public async Task<ParkingAiRecommendResult?> RecommendGateInLocationAsync(
        ParkingAiRecommendRequest request,
        CancellationToken ct)
    {
        if (!_options.Enabled || string.IsNullOrWhiteSpace(_baseUrl) || string.IsNullOrWhiteSpace(request.ContainerNumber))
        {
            return null;
        }

        var normalizedCargo = ResolveCargoType(request.CargoType);
        var normalizedHold = ResolveHoldType(request.HoldType);
        var resolvedWeight = ResolveWeightKg(request.SizeFeet, request.WeightKg);
        var isReefer = string.Equals(normalizedCargo, "REEFER", StringComparison.OrdinalIgnoreCase);

        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(_timeout);

            using var httpRequest = new HttpRequestMessage(
                HttpMethod.Post,
                $"{_baseUrl}/api/v2/planning/locations/recommend");

            if (request.ClientId != Guid.Empty)
            {
                httpRequest.Headers.TryAddWithoutValidation("X-Client-Id", request.ClientId.ToString());
            }

            if (request.SiteId != Guid.Empty)
            {
                httpRequest.Headers.TryAddWithoutValidation("X-Site-Id", request.SiteId.ToString());
            }

            if (!string.IsNullOrWhiteSpace(_options.ServiceKey))
            {
                httpRequest.Headers.TryAddWithoutValidation("X-Service-Key", _options.ServiceKey.Trim());
            }
            else if (!string.IsNullOrWhiteSpace(request.AuthorizationHeader))
            {
                var header = request.AuthorizationHeader.Trim();
                if (!header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
                {
                    header = $"Bearer {header}";
                }

                httpRequest.Headers.TryAddWithoutValidation("Authorization", header);
            }

            var payload = new
            {
                container_number = request.ContainerNumber.Trim().ToUpperInvariant(),
                size = request.SizeFeet is 45 or 40 ? request.SizeFeet : 20,
                cargo_type = normalizedCargo,
                weight_kg = resolvedWeight,
                is_reefer = isReefer,
                requires_power = isReefer,
                hold_type = normalizedHold,
                container_type = string.IsNullOrWhiteSpace(request.ContainerType) ? null : request.ContainerType.Trim(),
                movement_category = string.IsNullOrWhiteSpace(request.MovementCategory) ? null : request.MovementCategory.Trim(),
                special_handling = string.IsNullOrWhiteSpace(request.SpecialHandling) ? null : request.SpecialHandling.Trim(),
                task_type = string.IsNullOrWhiteSpace(request.TaskType) ? "DROP" : request.TaskType.Trim().ToUpperInvariant(),
                top_k = Math.Clamp(request.TopK, 1, 50),
                exclude_locations = request.ExcludeLocations is { Count: > 0 } ? request.ExcludeLocations : null
            };

            httpRequest.Content = JsonContent.Create(payload, options: JsonOptions);

            using var response = await _httpClient.SendAsync(httpRequest, timeoutCts.Token);
            if (!response.IsSuccessStatusCode)
            {
                var body = await SafeReadBodyAsync(response, timeoutCts.Token);
                _logger.LogWarning(
                    "CFS.ParkingAI recommend returned {StatusCode} for container {ContainerNo}: {Body}",
                    (int)response.StatusCode,
                    request.ContainerNumber,
                    body);
                return null;
            }

            var rawJson = await response.Content.ReadAsStringAsync(timeoutCts.Token);
            return ParseRecommendResponse(rawJson);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                ex,
                "CFS.ParkingAI recommendation request failed for container {ContainerNo}.",
                request.ContainerNumber);
            return null;
        }
    }

    private string ResolveCargoType(string? cargoType)
    {
        var fallback = string.IsNullOrWhiteSpace(_options.DefaultCargoType)
            ? "DRY"
            : _options.DefaultCargoType.Trim().ToUpperInvariant();

        if (string.IsNullOrWhiteSpace(cargoType))
        {
            return fallback;
        }

        var normalized = cargoType.Trim().ToUpperInvariant();
        return normalized is "DRY" or "REEFER" or "HAZMAT" or "OOG" or "EMPTY"
            ? normalized
            : fallback;
    }

    private string ResolveHoldType(string? holdType)
    {
        var fallback = string.IsNullOrWhiteSpace(_options.DefaultHoldType)
            ? "NONE"
            : _options.DefaultHoldType.Trim().ToUpperInvariant();

        if (string.IsNullOrWhiteSpace(holdType))
        {
            return fallback;
        }

        var normalized = holdType.Trim().ToUpperInvariant().Replace("_HOLD", string.Empty);
        return normalized is "NONE" or "CUSTOMS" or "REGULATORY" or "SECURITY" or "SYSTEM"
            ? normalized
            : fallback;
    }

    private double ResolveWeightKg(int sizeFeet, double? weightKg)
    {
        if (weightKg.HasValue && weightKg.Value > 0)
        {
            return Math.Min(weightKg.Value, 60000);
        }

        var configuredDefault = sizeFeet switch
        {
            45 => _options.DefaultWeight45FtKg,
            40 => _options.DefaultWeight40FtKg,
            _ => _options.DefaultWeight20FtKg
        };

        if (configuredDefault > 0 && configuredDefault <= 60000)
        {
            return configuredDefault;
        }

        return sizeFeet switch
        {
            45 => 26000,
            40 => 24000,
            _ => 14000
        };
    }

    private static ParkingAiRecommendResult? ParseRecommendResponse(string rawJson)
    {
        if (string.IsNullOrWhiteSpace(rawJson))
        {
            return null;
        }

        using var doc = JsonDocument.Parse(rawJson);
        var root = doc.RootElement;
        var status = root.TryGetProperty("status", out var statusProp) && statusProp.ValueKind == JsonValueKind.String
            ? statusProp.GetString() ?? string.Empty
            : string.Empty;
        var rationale = root.TryGetProperty("ai_rationale", out var ratProp) && ratProp.ValueKind == JsonValueKind.String
            ? ratProp.GetString()
            : null;

        var candidates = new List<ParkingAiCandidateResult>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (root.TryGetProperty("recommended_slot", out var recSlotProp) && recSlotProp.ValueKind == JsonValueKind.Object)
        {
            TryAddCandidate(recSlotProp, candidates, seen);
        }

        if (root.TryGetProperty("candidates", out var candArrayProp) && candArrayProp.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in candArrayProp.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.Object)
                {
                    TryAddCandidate(item, candidates, seen);
                }
            }
        }

        return new ParkingAiRecommendResult(status, candidates, rationale);
    }

    private static void TryAddCandidate(
        JsonElement item,
        List<ParkingAiCandidateResult> candidates,
        HashSet<string> seen)
    {
        if (!item.TryGetProperty("parking_location", out var locProp) || locProp.ValueKind != JsonValueKind.String)
        {
            return;
        }

        var location = locProp.GetString()?.Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(location) || !seen.Add(location))
        {
            return;
        }

        var score = item.TryGetProperty("ai_score", out var scoreProp) && scoreProp.TryGetDouble(out var parsedScore)
            ? parsedScore
            : 0d;

        var matchedRuleId = item.TryGetProperty("matched_rule_id", out var ruleIdProp) && ruleIdProp.ValueKind == JsonValueKind.String
            ? ruleIdProp.GetString()
            : null;
        var matchedRuleName = item.TryGetProperty("matched_rule_name", out var ruleNameProp) && ruleNameProp.ValueKind == JsonValueKind.String
            ? ruleNameProp.GetString()
            : null;
        var explanation = item.TryGetProperty("explanation", out var expProp) && expProp.ValueKind == JsonValueKind.String
            ? expProp.GetString()
            : null;

        candidates.Add(new ParkingAiCandidateResult(
            location,
            score,
            matchedRuleId,
            matchedRuleName,
            explanation));
    }

    private static async Task<string> SafeReadBodyAsync(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            var text = await response.Content.ReadAsStringAsync(ct);
            return text.Length > 300 ? text[..300] : text;
        }
        catch
        {
            return string.Empty;
        }
    }
}
