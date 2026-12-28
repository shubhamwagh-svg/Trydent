using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using CFS.YardOps.Application.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CFS.YardOps.Infrastructure.Gate;

public sealed class GateOptions
{
    public const string Section = "Gate";

    public bool Enabled { get; set; } = true;
    public string BaseUrl { get; set; } = "http://cfs-gate";
    public int TimeoutSeconds { get; set; } = 3;
}

/// <summary>
/// Non-blocking HTTP publisher to CFS.Gate's internal High Risk event endpoint.
/// Never throws on network errors, missing config, or upstream failures.
/// </summary>
public sealed class GateHighRiskClient : IGateHighRiskClient
{
    private static readonly SocketsHttpHandler SharedHttpHandler = new()
    {
        PooledConnectionLifetime = TimeSpan.FromMinutes(5)
    };

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly GateOptions _options;
    private readonly ILogger<GateHighRiskClient> _logger;
    private readonly HttpClient _httpClient;
    private readonly string? _baseUrl;
    private readonly TimeSpan _timeout;

    public GateHighRiskClient(
        IOptions<GateOptions> options,
        ILogger<GateHighRiskClient> logger)
        : this(options, logger, new HttpClient(SharedHttpHandler, disposeHandler: false))
    {
    }

    internal GateHighRiskClient(
        IOptions<GateOptions> options,
        ILogger<GateHighRiskClient> logger,
        HttpClient httpClient)
    {
        _options = options?.Value ?? throw new ArgumentNullException(nameof(options));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));

        _baseUrl = string.IsNullOrWhiteSpace(_options.BaseUrl)
            ? null
            : _options.BaseUrl.Trim().TrimEnd('/');

        var seconds = _options.TimeoutSeconds > 0
            ? Math.Clamp(_options.TimeoutSeconds, 1, 15)
            : 3;
        _timeout = TimeSpan.FromSeconds(seconds);
    }

    public async Task NotifyActivitySafeAsync(
        HighRiskActivityPublishRequest request,
        CancellationToken ct = default)
    {
        if (!_options.Enabled || string.IsNullOrWhiteSpace(_baseUrl))
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(request.ContainerNo) ||
            string.Equals(request.ContainerNo.Trim(), "UNKNOWN", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(_timeout);

            using var msg = new HttpRequestMessage(
                HttpMethod.Post,
                $"{_baseUrl}/api/v1/inventory/high-risk/internal/events");

            msg.Headers.TryAddWithoutValidation("X-Client-Id", request.ClientId.ToString());
            msg.Headers.TryAddWithoutValidation("X-Site-Id", request.SiteId.ToString());
            if (!string.IsNullOrWhiteSpace(request.AuthorizationHeader) &&
                AuthenticationHeaderValue.TryParse(request.AuthorizationHeader, out var auth))
            {
                msg.Headers.Authorization = auth;
            }

            msg.Content = JsonContent.Create(new
            {
                containerNo = request.ContainerNo.Trim().ToUpperInvariant(),
                eventType = request.EventType,
                details = request.Details,
                actor = request.Actor,
                occurredAt = request.OccurredAt ?? DateTimeOffset.UtcNow,
                location = request.Location
            }, options: JsonOptions);

            using var resp = await _httpClient.SendAsync(msg, timeoutCts.Token);
            if (!resp.IsSuccessStatusCode)
            {
                _logger.LogDebug(
                    "CFS.Gate high-risk internal event call returned {StatusCode} for container {ContainerNo} ({EventType}).",
                    (int)resp.StatusCode,
                    request.ContainerNo,
                    request.EventType);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Caller cancelled; ignore for non-blocking side effect.
        }
        catch (Exception ex)
        {
            _logger.LogDebug(
                ex,
                "Non-fatal: failed to publish high-risk activity event {EventType} for container {ContainerNo} to CFS.Gate.",
                request.EventType,
                request.ContainerNo);
        }
    }
}
