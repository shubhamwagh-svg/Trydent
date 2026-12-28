using System.Net.Http;
using System.Text.Json;
using CFS.Gate.Application.Abstractions.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace CFS.Gate.Infrastructure.Services;

public class SiteAutoTaskReader : ISiteAutoTaskReader
{
    private static readonly SocketsHttpHandler SharedHttpHandler = new()
    {
        PooledConnectionLifetime = TimeSpan.FromMinutes(5)
    };

    private readonly string? _adminBaseUrl;
    private readonly TimeSpan _timeout;
    private readonly string? _adminConnectionString;
    private readonly ILogger<SiteAutoTaskReader> _logger;
    private readonly HttpClient _httpClient;

    public SiteAutoTaskReader(
        IConfiguration configuration,
        ILogger<SiteAutoTaskReader> logger)
        : this(configuration, logger, new HttpClient(SharedHttpHandler, disposeHandler: false))
    {
    }

    public SiteAutoTaskReader(
        IConfiguration configuration,
        ILogger<SiteAutoTaskReader> logger,
        HttpClient httpClient)
    {
        _logger = logger;
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));

        var rawBaseUrl = configuration["Admin:BaseUrl"] ?? configuration["Admin__BaseUrl"];
        _adminBaseUrl = string.IsNullOrWhiteSpace(rawBaseUrl)
            ? null
            : rawBaseUrl.Trim().TrimEnd('/');

        var timeoutRaw = configuration["Admin:TimeoutSeconds"] ?? configuration["Admin__TimeoutSeconds"];
        var timeoutSeconds = int.TryParse(timeoutRaw, out var parsedTimeout) && parsedTimeout > 0
            ? Math.Clamp(parsedTimeout, 1, 30)
            : 3;
        _timeout = TimeSpan.FromSeconds(timeoutSeconds);

        _adminConnectionString = ResolveAdminConnectionString(configuration, logger);
    }

    public async Task<bool> IsAutoTaskEnabledAsync(Guid siteId, string? authorizationHeader, CancellationToken ct)
    {
        if (siteId == Guid.Empty)
        {
            return false;
        }

        // 1. Primary: verify from Admin Site API (/api/sites/{SiteId}) when configured.
        if (!string.IsNullOrWhiteSpace(_adminBaseUrl))
        {
            try
            {
                using var httpCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                httpCts.CancelAfter(_timeout);

                using var request = new HttpRequestMessage(HttpMethod.Get, $"{_adminBaseUrl}/api/sites/{siteId}");
                if (!string.IsNullOrWhiteSpace(authorizationHeader))
                {
                    var header = authorizationHeader.Trim();
                    if (!header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
                    {
                        header = $"Bearer {header}";
                    }
                    request.Headers.TryAddWithoutValidation("Authorization", header);
                }

                using var response = await _httpClient.SendAsync(request, httpCts.Token);
                if (response.IsSuccessStatusCode)
                {
                    var body = await response.Content.ReadAsStringAsync(httpCts.Token);
                    if (TryExtractAutoTask(body, out var setting))
                    {
                        return IsOn(setting);
                    }
                }
                else
                {
                    _logger.LogDebug(
                        "Admin Site API /api/sites/{SiteId} returned {StatusCode}; falling back to Admin DB lookup.",
                        siteId,
                        (int)response.StatusCode);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(
                    ex,
                    "Failed to verify AutoTask from Admin Site API for site {SiteId}; falling back to Admin DB lookup.",
                    siteId);
            }
        }

        // 2. Fallback: read "Sites"."AutoTask" directly from cfs_admin (e.g. when Gate Operator tokens lack Admin read roles).
        if (!string.IsNullOrWhiteSpace(_adminConnectionString))
        {
            try
            {
                await using var conn = new NpgsqlConnection(_adminConnectionString);
                await conn.OpenAsync(ct);

                await using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT \"AutoTask\" FROM public.\"Sites\" WHERE \"Id\" = @siteId LIMIT 1;";
                cmd.Parameters.AddWithValue("@siteId", siteId);

                var scalar = await cmd.ExecuteScalarAsync(ct);
                if (scalar is string setting)
                {
                    return IsOn(setting);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(
                    ex,
                    "Failed to verify AutoTask from Admin DB for site {SiteId}. Treating AutoTask as off.",
                    siteId);
            }
        }

        return false;
    }

    internal static bool IsOn(string? value) =>
        !string.IsNullOrWhiteSpace(value) && string.Equals(value.Trim(), "on", StringComparison.OrdinalIgnoreCase);

    internal static bool TryExtractAutoTask(string json, out string? setting)
    {
        setting = null;
        if (string.IsNullOrWhiteSpace(json))
        {
            return false;
        }

        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                return false;
            }

            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                if (string.Equals(prop.Name, "autoTask", StringComparison.OrdinalIgnoreCase))
                {
                    setting = prop.Value.ValueKind == JsonValueKind.String
                        ? prop.Value.GetString()
                        : prop.Value.ValueKind == JsonValueKind.True
                            ? "on"
                            : prop.Value.ValueKind == JsonValueKind.False
                                ? "off"
                                : null;
                    return setting is not null || prop.Value.ValueKind == JsonValueKind.Null;
                }
            }
        }
        catch
        {
            // Ignore malformed JSON and allow fallback handling.
        }

        return false;
    }

    private static string? ResolveAdminConnectionString(IConfiguration configuration, ILogger logger)
    {
        var explicitAdmin = configuration.GetConnectionString("AdminDb")
            ?? configuration.GetConnectionString("Admin")
            ?? configuration["ConnectionStrings:AdminDb"]
            ?? configuration["ConnectionStrings:Admin"]
            ?? configuration["ConnectionStrings__AdminDb"]
            ?? configuration["ConnectionStrings__Admin"];

        if (!string.IsNullOrWhiteSpace(explicitAdmin))
        {
            return explicitAdmin;
        }

        var basePostgres = configuration.GetConnectionString("Postgres")
            ?? configuration["ConnectionStrings:Postgres"]
            ?? configuration["ConnectionStrings__Postgres"];

        if (string.IsNullOrWhiteSpace(basePostgres))
        {
            return null;
        }

        try
        {
            var builder = new NpgsqlConnectionStringBuilder(basePostgres)
            {
                Database = "cfs_admin",
                Timeout = 2,
                CommandTimeout = 2
            };
            return builder.ConnectionString;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to derive Admin DB connection string from Postgres connection string.");
            return null;
        }
    }
}
