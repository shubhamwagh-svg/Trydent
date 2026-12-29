using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using CFS.Gate.Application.Abstractions.Services;
using CFS.Gate.Infrastructure.Repositories;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace CFS.Gate.Infrastructure.Services;

public class YardOpsTaskCreator : IYardOpsTaskCreator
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

    private readonly string? _baseUrl;
    private readonly TimeSpan _timeout;
    private readonly string? _connectionString;
    private readonly ILogger<YardOpsTaskCreator> _logger;
    private readonly HttpClient _httpClient;

    public YardOpsTaskCreator(
        IConfiguration configuration,
        ILogger<YardOpsTaskCreator> logger)
        : this(configuration, logger, new HttpClient(SharedHttpHandler, disposeHandler: false))
    {
    }

    public YardOpsTaskCreator(
        IConfiguration configuration,
        ILogger<YardOpsTaskCreator> logger,
        HttpClient httpClient)
    {
        _logger = logger;
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));

        var rawBaseUrl = configuration["YardOps:BaseUrl"] ?? configuration["YardOps__BaseUrl"];
        _baseUrl = string.IsNullOrWhiteSpace(rawBaseUrl)
            ? null
            : rawBaseUrl.Trim().TrimEnd('/');

        var timeoutRaw = configuration["YardOps:TimeoutSeconds"] ?? configuration["YardOps__TimeoutSeconds"];
        var timeoutSeconds = int.TryParse(timeoutRaw, out var parsedTimeout) && parsedTimeout > 0
            ? Math.Clamp(parsedTimeout, 1, 30)
            : 5;
        _timeout = TimeSpan.FromSeconds(timeoutSeconds);

        _connectionString = YardOpsConnectionStringHelper.Resolve(configuration, logger);
    }

    public virtual async Task<string?> FindOpenGateInDropTaskIdAsync(
        Guid clientId,
        Guid siteId,
        string containerNumber,
        CancellationToken ct)
    {
        var normContainer = (containerNumber ?? string.Empty).Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(normContainer) || string.IsNullOrWhiteSpace(_connectionString))
        {
            return null;
        }

        try
        {
            await using var conn = new NpgsqlConnection(_connectionString);
            await conn.OpenAsync(ct);
            return await FindOpenGateInDropTaskIdCoreAsync(conn, tx: null, clientId, siteId, normContainer, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                ex,
                "Failed to query existing open Gate-In DROP task for container {ContainerNo} (Site {SiteId}).",
                normContainer,
                siteId);
            return null;
        }
    }

    public async Task<GateInTaskCreationResult> CreateGateInDropTaskAsync(
        GateInTaskRequest request,
        CancellationToken ct)
    {
        var normContainer = (request.ContainerNumber ?? string.Empty).Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(normContainer))
        {
            return new GateInTaskCreationResult(false, false, Error: "Container number is required.");
        }

        var normalizedSize = NormalizeContainerSize(request.ContainerSize);
        var resolvedCycle = string.IsNullOrWhiteSpace(request.Cycle)
            ? "IMPORT"
            : request.Cycle.Trim().ToUpperInvariant();
        var containerType = string.IsNullOrWhiteSpace(request.ContainerType)
            ? null
            : request.ContainerType.Trim();
        var equipmentId = string.IsNullOrWhiteSpace(request.EquipmentId)
            ? null
            : request.EquipmentId.Trim();
        var notes = string.IsNullOrWhiteSpace(request.Notes)
            ? null
            : request.Notes.Trim();

        string? httpError = null;
        if (!string.IsNullOrWhiteSpace(_baseUrl))
        {
            try
            {
                using var httpCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                httpCts.CancelAfter(_timeout);

                using var httpRequest = new HttpRequestMessage(HttpMethod.Post, $"{_baseUrl}/api/tasks");
                httpRequest.Headers.TryAddWithoutValidation("X-Client-Id", request.ClientId.ToString());
                httpRequest.Headers.TryAddWithoutValidation("X-Site-Id", request.SiteId.ToString());

                if (!string.IsNullOrWhiteSpace(request.AuthorizationHeader))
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
                    type = "DROP",
                    priority = "MEDIUM",
                    status = "UNASSIGNED",
                    containerNo = normContainer,
                    containerSize = normalizedSize,
                    containerType,
                    cycle = resolvedCycle,
                    source = "GATE",
                    destination = (string?)null,
                    autoSuggestDestination = request.AutoSuggestDestination,
                    cargoStatus = string.IsNullOrWhiteSpace(request.CargoStatus) ? null : request.CargoStatus.Trim().ToUpperInvariant(),
                    movementCategory = string.IsNullOrWhiteSpace(request.MovementCategory) ? null : request.MovementCategory.Trim().ToUpperInvariant(),
                    specialHandling = string.IsNullOrWhiteSpace(request.SpecialHandling) ? null : request.SpecialHandling.Trim().ToUpperInvariant(),
                    equipmentId,
                    notes
                };

                httpRequest.Content = JsonContent.Create(payload, options: JsonOptions);

                using var response = await _httpClient.SendAsync(httpRequest, httpCts.Token);
                if (response.IsSuccessStatusCode)
                {
                    var createdTaskId = await TryReadTaskIdAsync(response, httpCts.Token);
                    _logger.LogInformation(
                        "Gate-In auto-created YardOps task {TaskId} via HTTP API for container {ContainerNo} (Visit {VisitNumber}).",
                        createdTaskId ?? "(unknown)",
                        normContainer,
                        request.VisitNumber);

                    return new GateInTaskCreationResult(true, UsedFallback: false, TaskId: createdTaskId);
                }

                var errorBody = await SafeReadBodyAsync(response, httpCts.Token);

                // Do not bypass business holds or duplicate-task conflicts via DB fallback.
                if (response.StatusCode is HttpStatusCode.Conflict or HttpStatusCode.UnprocessableEntity)
                {
                    _logger.LogWarning(
                        "YardOps HTTP API rejected Gate-In task for container {ContainerNo} with {StatusCode}: {Body}. Skipping fallback.",
                        normContainer,
                        (int)response.StatusCode,
                        errorBody);

                    return new GateInTaskCreationResult(
                        false,
                        UsedFallback: false,
                        Error: $"YardOps rejected task ({(int)response.StatusCode}): {errorBody}");
                }

                httpError = string.IsNullOrWhiteSpace(errorBody)
                    ? $"YardOps HTTP API returned {(int)response.StatusCode} ({response.StatusCode})."
                    : $"YardOps HTTP API returned {(int)response.StatusCode}: {errorBody}";

                _logger.LogWarning(
                    "YardOps HTTP API returned {StatusCode} for container {ContainerNo}: {Body}. Invoking DB fallback.",
                    (int)response.StatusCode,
                    normContainer,
                    errorBody);
            }
            catch (Exception ex)
            {
                httpError = $"YardOps HTTP API call failed: {ex.Message}";
                _logger.LogWarning(
                    ex,
                    "YardOps HTTP API call failed for container {ContainerNo} (Visit {VisitNumber}). Invoking DB fallback.",
                    normContainer,
                    request.VisitNumber);
            }
        }
        else
        {
            httpError = "YardOps:BaseUrl is not configured.";
            _logger.LogWarning(
                "YardOps:BaseUrl is not configured. Using live DB fallback for Gate-In container {ContainerNo} (Visit {VisitNumber}).",
                normContainer,
                request.VisitNumber);
        }

        var fallbackResult = await ExecuteDatabaseFallbackAsync(
            request,
            normContainer,
            normalizedSize,
            containerType,
            resolvedCycle,
            equipmentId,
            notes,
            ct);

        if (!fallbackResult.Succeeded && !string.IsNullOrWhiteSpace(httpError))
        {
            var combinedError = string.IsNullOrWhiteSpace(fallbackResult.Error)
                ? httpError
                : $"{httpError} Live fallback also failed: {fallbackResult.Error}";
            return fallbackResult with { Error = combinedError };
        }

        return fallbackResult;
    }

    private static async Task<string?> FindOpenGateInDropTaskIdCoreAsync(
        NpgsqlConnection conn,
        NpgsqlTransaction? tx,
        Guid clientId,
        Guid siteId,
        string normContainer,
        CancellationToken ct)
    {
        await using var existingCmd = new NpgsqlCommand(@"
            SELECT id
            FROM public.yard_tasks
            WHERE client_id = @clientId
              AND site_id = @siteId
              AND UPPER(container_no) = @containerNo
              AND UPPER(type) = 'DROP'
              AND UPPER(source) = 'GATE'
              AND NOT is_deleted
              AND UPPER(status) NOT IN ('COMPLETED', 'CANCELLED')
            LIMIT 1;", conn, tx);

        existingCmd.Parameters.AddWithValue("@clientId", clientId);
        existingCmd.Parameters.AddWithValue("@siteId", siteId);
        existingCmd.Parameters.AddWithValue("@containerNo", normContainer);

        return await existingCmd.ExecuteScalarAsync(ct) as string;
    }

    protected virtual async Task<GateInTaskCreationResult> ExecuteDatabaseFallbackAsync(
        GateInTaskRequest request,
        string normContainer,
        string? normalizedSize,
        string? containerType,
        string resolvedCycle,
        string? equipmentId,
        string? notes,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(_connectionString))
        {
            _logger.LogError(
                "YardOps DB fallback skipped for container {ContainerNo}: YardOps database connection string is not configured.",
                normContainer);
            return new GateInTaskCreationResult(false, UsedFallback: true, Error: "YardOps DB connection string is not configured.");
        }

        try
        {
            await using var conn = new NpgsqlConnection(_connectionString);
            await conn.OpenAsync(ct);
            await using var tx = await conn.BeginTransactionAsync(ct);

            // Prevent concurrent Gate-In fallback requests for the same tenant from colliding on TSK-XXXXXX IDs.
            await using (var lockCmd = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtext(@clientKey));", conn, tx))
            {
                lockCmd.Parameters.AddWithValue("@clientKey", request.ClientId.ToString());
                await lockCmd.ExecuteNonQueryAsync(ct);
            }

            // 1. Respect active holds on container.
            await using (var holdCmd = new NpgsqlCommand(@"
                SELECT type, reason
                FROM public.container_holds
                WHERE client_id = @clientId
                  AND site_id = @siteId
                  AND UPPER(container_no) = @containerNo
                  AND is_active = TRUE
                LIMIT 1;", conn, tx))
            {
                holdCmd.Parameters.AddWithValue("@clientId", request.ClientId);
                holdCmd.Parameters.AddWithValue("@siteId", request.SiteId);
                holdCmd.Parameters.AddWithValue("@containerNo", normContainer);

                await using var holdReader = await holdCmd.ExecuteReaderAsync(ct);
                if (await holdReader.ReadAsync(ct))
                {
                    var holdType = holdReader.IsDBNull(0) ? "Hold" : holdReader.GetString(0);
                    var holdReason = holdReader.IsDBNull(1) ? string.Empty : holdReader.GetString(1);
                    await holdReader.CloseAsync();
                    await tx.RollbackAsync(ct);

                    _logger.LogWarning(
                        "YardOps DB fallback skipped task for container {ContainerNo} due to active {HoldType} hold ({HoldReason}).",
                        normContainer,
                        holdType,
                        holdReason);

                    return new GateInTaskCreationResult(false, UsedFallback: true, Error: $"Container on active {holdType} hold.");
                }
            }

            // 2. Avoid creating duplicate open Gate-In DROP task for the same container.
            var existingId = await FindOpenGateInDropTaskIdCoreAsync(
                conn,
                tx,
                request.ClientId,
                request.SiteId,
                normContainer,
                ct);
            if (!string.IsNullOrWhiteSpace(existingId))
            {
                await tx.CommitAsync(ct);
                _logger.LogInformation(
                    "YardOps DB fallback found existing open Gate-In DROP task {TaskId} for container {ContainerNo}.",
                    existingId,
                    normContainer);
                return new GateInTaskCreationResult(true, UsedFallback: true, TaskId: existingId);
            }

            // 3. Generate next TSK-XXXXXX id.
            var nextNum = 1001;
            await using (var idCmd = new NpgsqlCommand(@"
                SELECT id
                FROM public.yard_tasks
                WHERE client_id = @clientId AND id LIKE 'TSK-%'
                ORDER BY id DESC
                LIMIT 1;", conn, tx))
            {
                idCmd.Parameters.AddWithValue("@clientId", request.ClientId);
                var lastId = await idCmd.ExecuteScalarAsync(ct) as string;
                if (!string.IsNullOrWhiteSpace(lastId) && lastId.Length >= 10 && int.TryParse(lastId[4..], out var parsed))
                {
                    nextNum = parsed + 1;
                }
            }

            var taskId = $"TSK-{nextNum:D6}";
            var now = DateTimeOffset.UtcNow;
            var createdBy = string.IsNullOrWhiteSpace(request.CreatedBy) ? "system" : request.CreatedBy.Trim();
            var statusHistoryJson = JsonSerializer.Serialize(
                new[]
                {
                    new
                    {
                        at = now,
                        from = (string?)null,
                        to = "UNASSIGNED",
                        changedBy = createdBy
                    }
                },
                JsonOptions);

            // 4. Insert yard_tasks row.
            await using (var insertTaskCmd = new NpgsqlCommand(@"
                INSERT INTO public.yard_tasks (
                    id, client_id, site_id, type, priority, status,
                    container_no, container_size, container_type, cycle,
                    source, destination, equipment_id, due, sla,
                    created_at, created_by, updated_at, notes,
                    status_history_json, is_deleted
                )
                VALUES (
                    @id, @clientId, @siteId, 'DROP', 'MEDIUM', 'UNASSIGNED',
                    @containerNo, @containerSize, @containerType, @cycle,
                    'GATE', '', @equipmentId, NULL, 'ON_TRACK',
                    @createdAt, @createdBy, @updatedAt, @notes,
                    @statusHistoryJson, FALSE
                );", conn, tx))
            {
                insertTaskCmd.Parameters.AddWithValue("@id", taskId);
                insertTaskCmd.Parameters.AddWithValue("@clientId", request.ClientId);
                insertTaskCmd.Parameters.AddWithValue("@siteId", request.SiteId);
                insertTaskCmd.Parameters.AddWithValue("@containerNo", normContainer);
                insertTaskCmd.Parameters.AddWithValue("@containerSize", (object?)normalizedSize ?? DBNull.Value);
                insertTaskCmd.Parameters.AddWithValue("@containerType", (object?)containerType ?? DBNull.Value);
                insertTaskCmd.Parameters.AddWithValue("@cycle", resolvedCycle);
                insertTaskCmd.Parameters.AddWithValue("@equipmentId", (object?)equipmentId ?? DBNull.Value);
                insertTaskCmd.Parameters.AddWithValue("@createdAt", now);
                insertTaskCmd.Parameters.AddWithValue("@createdBy", createdBy);
                insertTaskCmd.Parameters.AddWithValue("@updatedAt", now);
                insertTaskCmd.Parameters.AddWithValue("@notes", (object?)notes ?? DBNull.Value);
                insertTaskCmd.Parameters.AddWithValue("@statusHistoryJson", statusHistoryJson);
                await insertTaskCmd.ExecuteNonQueryAsync(ct);
            }

            // 5. Insert default steps.
            (int No, string Label)[] steps =
            [
                (1, "Pick up container at GATE"),
                (2, "Move to destination"),
                (3, "Drop and confirm")
            ];

            foreach (var step in steps)
            {
                await using var stepCmd = new NpgsqlCommand(@"
                    INSERT INTO public.yard_task_steps (id, task_id, no, label, state)
                    VALUES (gen_random_uuid(), @taskId, @no, @label, 'PENDING');", conn, tx);
                stepCmd.Parameters.AddWithValue("@taskId", taskId);
                stepCmd.Parameters.AddWithValue("@no", step.No);
                stepCmd.Parameters.AddWithValue("@label", step.Label);
                await stepCmd.ExecuteNonQueryAsync(ct);
            }

            // 6. Insert default validations.
            (string Code, string Label)[] validations =
            [
                ("SOURCE_AVAILABLE", "Source slot available"),
                ("DESTINATION_AVAILABLE", "Destination slot available"),
                ("NO_ACTIVE_HOLD", "No active container hold"),
                ("EQUIPMENT_TYPE_VALID", "Equipment type valid for move"),
                ("WEIGHT_CATEGORY_ALLOWED", "Weight category allowed")
            ];

            foreach (var v in validations)
            {
                await using var valCmd = new NpgsqlCommand(@"
                    INSERT INTO public.yard_task_validations (id, task_id, code, label, passed)
                    VALUES (gen_random_uuid(), @taskId, @code, @label, TRUE);", conn, tx);
                valCmd.Parameters.AddWithValue("@taskId", taskId);
                valCmd.Parameters.AddWithValue("@code", v.Code);
                valCmd.Parameters.AddWithValue("@label", v.Label);
                await valCmd.ExecuteNonQueryAsync(ct);
            }

            // 7. Insert audit log.
            await using (var auditCmd = new NpgsqlCommand(@"
                INSERT INTO public.task_audit_logs (
                    id, client_id, site_id, task_id, entity, action, details, performed_by, performed_at
                )
                VALUES (
                    gen_random_uuid(), @clientId, @siteId, @taskId, 'task', 'CREATE', @details, @performedBy, @performedAt
                );", conn, tx))
            {
                auditCmd.Parameters.AddWithValue("@clientId", request.ClientId);
                auditCmd.Parameters.AddWithValue("@siteId", request.SiteId);
                auditCmd.Parameters.AddWithValue("@taskId", taskId);
                auditCmd.Parameters.AddWithValue("@details", $"Task created for container {normContainer} from GATE to unassigned destination (Gate-In DB fallback)");
                auditCmd.Parameters.AddWithValue("@performedBy", createdBy);
                auditCmd.Parameters.AddWithValue("@performedAt", now);
                await auditCmd.ExecuteNonQueryAsync(ct);
            }

            await tx.CommitAsync(ct);

            _logger.LogWarning(
                "Gate-In auto-created YardOps task {TaskId} via live DB fallback for container {ContainerNo} (Visit {VisitNumber}).",
                taskId,
                normContainer,
                request.VisitNumber);

            return new GateInTaskCreationResult(true, UsedFallback: true, TaskId: taskId);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "YardOps DB fallback failed for Gate-In container {ContainerNo} (Visit {VisitNumber}).",
                normContainer,
                request.VisitNumber);
            return new GateInTaskCreationResult(false, UsedFallback: true, Error: ex.Message);
        }
    }

    internal static string? NormalizeContainerSize(string? rawSize)
    {
        if (string.IsNullOrWhiteSpace(rawSize))
        {
            return null;
        }

        var normalized = rawSize.Trim().ToUpperInvariant();
        if (normalized.Contains("45", StringComparison.Ordinal)) return "45FT";
        if (normalized.Contains("40", StringComparison.Ordinal)) return "40FT";
        if (normalized.Contains("20", StringComparison.Ordinal)) return "20FT";
        return normalized;
    }

    private static async Task<string?> TryReadTaskIdAsync(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            var body = await response.Content.ReadAsStringAsync(ct);
            if (string.IsNullOrWhiteSpace(body))
            {
                return null;
            }

            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("id", out var idProp) && idProp.ValueKind == JsonValueKind.String)
            {
                return idProp.GetString();
            }

            if (doc.RootElement.TryGetProperty("Id", out var idPascalProp) && idPascalProp.ValueKind == JsonValueKind.String)
            {
                return idPascalProp.GetString();
            }
        }
        catch
        {
            // Ignore malformed response body; task already succeeded.
        }

        return null;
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
