using System.Net.Http.Json;
using System.Text.Json;
using CFS.Gate.Application.Abstractions.Services;
using CFS.Gate.Application.Inventory.HighRisk;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace CFS.Gate.Infrastructure.Services;

public sealed class AlertsInternalClient : IAlertsInternalClient
{
    private static readonly SocketsHttpHandler SharedHttpHandler = new()
    {
        PooledConnectionLifetime = TimeSpan.FromMinutes(5)
    };

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly HttpClient httpClient;
    private readonly IConfiguration configuration;
    private readonly ILogger<AlertsInternalClient> logger;
    private readonly string? _baseUrl;
    private readonly TimeSpan _timeout;

    public AlertsInternalClient(
        IConfiguration configuration,
        ILogger<AlertsInternalClient> logger)
        : this(new HttpClient(SharedHttpHandler, disposeHandler: false), configuration, logger)
    {
    }

    internal AlertsInternalClient(
        HttpClient httpClient,
        IConfiguration configuration,
        ILogger<AlertsInternalClient> logger)
    {
        this.httpClient = httpClient;
        this.configuration = configuration;
        this.logger = logger;
        _baseUrl = ResolveBaseUrl(configuration);
        _timeout = ResolveTimeout(configuration);
    }

    public string AppBaseUrl => (configuration["AppBaseUrl"] ?? "https://smartyard.prosperinfotech.com").TrimEnd('/');

    public async Task<AlertsInternalRaiseResult> RaiseAlertAsync(AlertsInternalRaiseRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(_baseUrl))
        {
            return new AlertsInternalRaiseResult(false, ErrorMessage: "Alerts:BaseUrl is not configured.");
        }

        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(_timeout);

            using var msg = new HttpRequestMessage(HttpMethod.Post, $"{_baseUrl}/api/alerts/internal/raise");
            AttachScopeHeaders(msg, request.ClientId, request.SiteId, request.AuthorizationHeader);
            msg.Content = JsonContent.Create(new
            {
                code = request.Code,
                title = request.Title,
                description = request.Description,
                levelOverride = request.LevelOverride,
                containerNo = request.ContainerNo,
                location = request.Location,
                occurredAt = request.OccurredAt,
                sourceService = request.SourceService
            });

            using var response = await httpClient.SendAsync(msg, timeoutCts.Token);
            if (!response.IsSuccessStatusCode)
            {
                var body = await response.Content.ReadAsStringAsync(timeoutCts.Token);
                logger.LogWarning("CFS.Alerts internal raise returned {StatusCode}: {Body}", (int)response.StatusCode, body);
                return new AlertsInternalRaiseResult(false, ErrorMessage: $"Alerts HTTP {(int)response.StatusCode}");
            }

            var json = await response.Content.ReadFromJsonAsync<RaiseAlertApiPayload>(JsonOptions, timeoutCts.Token);
            return new AlertsInternalRaiseResult(
                Succeeded: true,
                AlertId: json?.Alert?.Id,
                AlertNumber: json?.Alert?.AlertNumber);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed calling CFS.Alerts /api/alerts/internal/raise for {ContainerNo}.", request.ContainerNo);
            return new AlertsInternalRaiseResult(false, ErrorMessage: ex.Message);
        }
    }

    public async Task<AlertsInternalEmailResult> SendEmailsAsync(AlertsInternalEmailRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(_baseUrl))
        {
            return new AlertsInternalEmailResult(false, [], "Alerts:BaseUrl is not configured.");
        }

        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(_timeout);

            using var msg = new HttpRequestMessage(HttpMethod.Post, $"{_baseUrl}/api/alerts/internal/emails/send");
            AttachScopeHeaders(msg, request.ClientId, request.SiteId, request.AuthorizationHeader);
            msg.Content = JsonContent.Create(new
            {
                alertId = request.AlertId,
                alertNumber = request.AlertNumber,
                subject = request.Subject,
                body = request.Body,
                recipients = request.Recipients
            });

            using var response = await httpClient.SendAsync(msg, timeoutCts.Token);
            if (!response.IsSuccessStatusCode)
            {
                var body = await response.Content.ReadAsStringAsync(timeoutCts.Token);
                logger.LogWarning("CFS.Alerts internal email send returned {StatusCode}: {Body}", (int)response.StatusCode, body);
                return new AlertsInternalEmailResult(false, [], $"Alerts email HTTP {(int)response.StatusCode}");
            }

            var payload = await response.Content.ReadFromJsonAsync<SendEmailsApiPayload>(JsonOptions, timeoutCts.Token);
            var recipients = payload?.Recipients ?? [];
            var anySent = recipients.Any(r => string.Equals(r.Status, "SENT", StringComparison.OrdinalIgnoreCase));
            return new AlertsInternalEmailResult(anySent, recipients);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed calling CFS.Alerts /api/alerts/internal/emails/send.");
            return new AlertsInternalEmailResult(false, [], ex.Message);
        }
    }

    private static void AttachScopeHeaders(HttpRequestMessage msg, Guid clientId, Guid siteId, string? authHeader)
    {
        if (clientId != Guid.Empty)
        {
            msg.Headers.TryAddWithoutValidation("X-Client-Id", clientId.ToString("D"));
        }
        if (siteId != Guid.Empty)
        {
            msg.Headers.TryAddWithoutValidation("X-Site-Id", siteId.ToString("D"));
        }
        if (!string.IsNullOrWhiteSpace(authHeader))
        {
            var header = authHeader.Trim();
            if (!header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            {
                header = $"Bearer {header}";
            }
            msg.Headers.TryAddWithoutValidation("Authorization", header);
        }
    }

    private static string? ResolveBaseUrl(IConfiguration configuration)
    {
        var raw = configuration["Alerts:BaseUrl"] ?? configuration["Alerts__BaseUrl"] ?? "http://cfs-alerts";
        return string.IsNullOrWhiteSpace(raw) ? null : raw.Trim().TrimEnd('/');
    }

    private static TimeSpan ResolveTimeout(IConfiguration configuration)
    {
        var seconds = int.TryParse(configuration["Alerts:TimeoutSeconds"], out var val) && val > 0
            ? Math.Clamp(val, 2, 30)
            : 5;
        return TimeSpan.FromSeconds(seconds);
    }

    private sealed class RaiseAlertApiPayload
    {
        public AlertSummaryPayload? Alert { get; set; }
    }

    private sealed class AlertSummaryPayload
    {
        public Guid Id { get; set; }
        public string? AlertNumber { get; set; }
    }

    private sealed class SendEmailsApiPayload
    {
        public IReadOnlyList<HighRiskRecipientOutcomeDto>? Recipients { get; set; }
    }
}
