using CFS.Alerts.Api.Authorization;
using CFS.Alerts.Api.ExceptionHandling;
using CFS.Alerts.Api.Hubs;
using CFS.Alerts.Api.Swagger;
using CFS.Alerts.Application;
using CFS.Alerts.Application.Abstractions;
using CFS.Alerts.Infrastructure;
using CFS.Alerts.Infrastructure.Data;
using FastEndpoints;
using FastEndpoints.Swagger;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<IRequestContextAccessor, HttpRequestContextAccessor>();

var signalRBuilder = builder.Services.AddSignalR(o =>
{
    o.KeepAliveInterval = TimeSpan.FromSeconds(15);
    o.ClientTimeoutInterval = TimeSpan.FromSeconds(30);
});

var azureSignalRCs = builder.Configuration["Azure:SignalR:ConnectionString"];
if (!string.IsNullOrWhiteSpace(azureSignalRCs))
{
    signalRBuilder.AddAzureSignalR(azureSignalRCs);
}

builder.Services.AddSingleton<IAlertRealtimeDispatcher, SignalRAlertRealtimeDispatcher>();

builder.Services.AddFastEndpoints().SwaggerDocument(o =>
{
    o.EnableJWTBearerAuth = true;
    o.ExcludeNonFastEndpoints = true;
    o.AutoTagPathSegmentIndex = 0;
    o.DocumentSettings = s =>
    {
        s.DocumentName = "v1";
        s.Title = "CFS Alerts & Device Monitoring API (PN 120)";
        s.Version = "v1";
        s.DocumentProcessors.Add(new SignalRDocumentProcessor());
    };
});

var signingKeys = JwtPublicKeyLoader.LoadAll(builder.Configuration, builder.Environment);
var clockSkewSeconds = Math.Clamp(builder.Configuration.GetValue<int?>("Jwt:ClockSkewSeconds") ?? 30, 0, 300);

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o =>
    {
        o.MapInboundClaims = false;
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = builder.Configuration["Jwt:Issuer"] ?? "CFS.Admin",
            ValidateAudience = true,
            ValidAudience = builder.Configuration["Jwt:Audience"] ?? "cfs-api",
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            IssuerSigningKeys = signingKeys,
            ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
            ClockSkew = TimeSpan.FromSeconds(clockSkewSeconds),
            NameClaimType = "unique_name",
            RoleClaimType = "role"
        };
        o.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var accessToken = context.Request.Query["access_token"];
                var path = context.HttpContext.Request.Path;
                if (!string.IsNullOrEmpty(accessToken) &&
                    (path.StartsWithSegments("/api/alerts/hub") || path.StartsWithSegments("/api/v1/alerts/hub")))
                {
                    context.Token = accessToken;
                }
                return Task.CompletedTask;
            }
        };
    });

builder.Services.AddAuthorization();
builder.Services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();
builder.Services.AddScoped<IAuthorizationHandler, PermissionAuthorizationHandler>();

builder.Services.AddCors(o => o.AddPolicy("cfs", p =>
{
    if (builder.Environment.IsDevelopment())
    {
        p.SetIsOriginAllowed(_ => true)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials();
    }
    else
    {
        var origins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? ["http://localhost:4200"];
        p.WithOrigins(origins.Select(x => x.TrimEnd('/')).ToArray())
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials();
    }
}));

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownNetworks.Clear();
    options.KnownProxies.Clear();
});

var app = builder.Build();

app.UseForwardedHeaders();
app.UseCors("cfs");

// Correlation ID header propagation
app.Use(async (context, next) =>
{
    var incomingCorrelationId = context.Request.Headers["X-Correlation-Id"].FirstOrDefault();
    if (!string.IsNullOrWhiteSpace(incomingCorrelationId) && incomingCorrelationId.Length <= 100)
    {
        context.TraceIdentifier = incomingCorrelationId;
    }
    context.Response.Headers["X-Correlation-Id"] = context.TraceIdentifier;
    await next();
});

// Transparent /api/v1/alerts and /api/v1/devices route rewrite for compatibility with CFS.Gate style routes
app.Use(async (context, next) =>
{
    var path = context.Request.Path.Value;
    if (!string.IsNullOrEmpty(path))
    {
        if (path.StartsWith("/api/v1/alerts", StringComparison.OrdinalIgnoreCase))
        {
            context.Request.Path = "/api/alerts" + path["/api/v1/alerts".Length..];
        }
        else if (path.StartsWith("/api/v1/devices", StringComparison.OrdinalIgnoreCase))
        {
            context.Request.Path = "/api/devices" + path["/api/v1/devices".Length..];
        }
    }
    await next();
});

app.UseMiddleware<ApiExceptionMiddleware>();

if (builder.Configuration.GetValue<bool?>("Swagger:Enabled") ?? true)
{
    app.UseSwaggerGen();
}

if (!app.Environment.IsDevelopment() && builder.Configuration.GetValue<bool>("HttpsRedirection:Enabled"))
{
    app.UseHttpsRedirection();
}

app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<SignalRScopeMiddleware>();
app.UseFastEndpoints();

app.MapHealthChecks("/health");
app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = r => r.Tags.Contains("ready") });
app.MapHub<AlertsHub>("/api/alerts/hub").RequireCors("cfs");

// Bootstrap the schema inside the pre-created Alerts database.
using (var scope = app.Services.CreateScope())
{
    try
    {
        var db = scope.ServiceProvider.GetRequiredService<AlertsDbContext>();
        if (db.Database.IsRelational())
        {
            await using var initTx = await db.Database.BeginTransactionAsync();
            await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(7260001);");
            await db.Database.ExecuteSqlRawAsync(@"
                CREATE SEQUENCE IF NOT EXISTS public.alert_number_seq START WITH 1 INCREMENT BY 1;

                CREATE TABLE IF NOT EXISTS public.alerts (
                    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
                    alert_number varchar(32) NOT NULL UNIQUE,
                    code varchar(80) NOT NULL,
                    module varchar(40) NOT NULL,
                    level varchar(20) NOT NULL,
                    status varchar(20) NOT NULL DEFAULT 'OPEN',
                    title varchar(250) NOT NULL,
                    description varchar(2000) NOT NULL,
                    system_action varchar(100) NOT NULL DEFAULT 'NONE',
                    basis varchar(30) NOT NULL,
                    client_id uuid NOT NULL,
                    site_id uuid NOT NULL,
                    container_no varchar(30),
                    task_id varchar(60),
                    yard_event_id varchar(80),
                    visit_id varchar(80),
                    hold_id varchar(80),
                    expected_value varchar(500),
                    actual_value varchar(500),
                    location varchar(150),
                    gps varchar(100),
                    occurred_at timestamptz NOT NULL DEFAULT now(),
                    raised_at timestamptz NOT NULL DEFAULT now(),
                    operator_id varchar(100),
                    equipment_id varchar(100),
                    device_id varchar(100),
                    user_id varchar(150),
                    customer_name varchar(150),
                    images_json text NOT NULL DEFAULT '[]',
                    documents_json text NOT NULL DEFAULT '[]',
                    assigned_to varchar(150),
                    acknowledged_by varchar(150),
                    acknowledged_at timestamptz,
                    due_at timestamptz NOT NULL,
                    escalation_level integer NOT NULL DEFAULT 0,
                    escalated_to varchar(150),
                    last_escalated_at timestamptz,
                    action_taken varchar(1000),
                    closure_reason varchar(500),
                    closed_by varchar(150),
                    closed_at timestamptz,
                    deduplication_key varchar(250) NOT NULL,
                    occurrence_count integer NOT NULL DEFAULT 1,
                    last_occurred_at timestamptz NOT NULL DEFAULT now(),
                    verification_summary varchar(1000),
                    source_service varchar(80),
                    security_hold_id uuid,
                    updated_at timestamptz NOT NULL DEFAULT now()
                );
                CREATE INDEX IF NOT EXISTS ix_alerts_tenant_status_raised ON public.alerts(client_id, site_id, status, raised_at DESC);
                CREATE INDEX IF NOT EXISTS ix_alerts_tenant_raised ON public.alerts(client_id, site_id, raised_at DESC);
                CREATE INDEX IF NOT EXISTS ix_alerts_tenant_module_raised ON public.alerts(client_id, site_id, module, raised_at DESC);
                CREATE INDEX IF NOT EXISTS ix_alerts_tenant_dedup ON public.alerts(client_id, site_id, deduplication_key);
                CREATE INDEX IF NOT EXISTS ix_alerts_tenant_container ON public.alerts(client_id, site_id, container_no);
                CREATE INDEX IF NOT EXISTS ix_alerts_tenant_device ON public.alerts(client_id, site_id, device_id);
                CREATE INDEX IF NOT EXISTS ix_alerts_status_due ON public.alerts(status, due_at);

                CREATE TABLE IF NOT EXISTS public.alert_history (
                    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
                    alert_id uuid NOT NULL REFERENCES public.alerts(id) ON DELETE RESTRICT,
                    client_id uuid NOT NULL,
                    site_id uuid NOT NULL,
                    action varchar(50) NOT NULL,
                    from_status varchar(30),
                    to_status varchar(30),
                    old_value varchar(500),
                    new_value varchar(500),
                    details varchar(2000) NOT NULL,
                    performed_by varchar(150) NOT NULL,
                    performed_by_user_id uuid,
                    performed_at timestamptz NOT NULL DEFAULT now()
                );
                CREATE INDEX IF NOT EXISTS ix_alert_history_alert ON public.alert_history(alert_id, performed_at DESC);

                CREATE TABLE IF NOT EXISTS public.alert_notes (
                    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
                    alert_id uuid NOT NULL REFERENCES public.alerts(id) ON DELETE RESTRICT,
                    client_id uuid NOT NULL,
                    site_id uuid NOT NULL,
                    text varchar(2000),
                    images_json text NOT NULL DEFAULT '[]',
                    documents_json text NOT NULL DEFAULT '[]',
                    created_by varchar(150) NOT NULL,
                    created_by_user_id uuid,
                    created_at timestamptz NOT NULL DEFAULT now()
                );
                CREATE INDEX IF NOT EXISTS ix_alert_notes_alert ON public.alert_notes(alert_id, created_at DESC);

                CREATE TABLE IF NOT EXISTS public.alert_rules (
                    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
                    client_id uuid NOT NULL,
                    site_id uuid NOT NULL,
                    code varchar(80) NOT NULL,
                    module varchar(40) NOT NULL,
                    level varchar(20) NOT NULL,
                    enabled boolean NOT NULL DEFAULT true,
                    threshold_value double precision,
                    threshold_unit varchar(50),
                    response_time_minutes integer NOT NULL,
                    escalate_to varchar(150) NOT NULL,
                    channels_json text NOT NULL DEFAULT '[""portal""]',
                    recipients_json text NOT NULL DEFAULT '[]',
                    notify_roles boolean NOT NULL DEFAULT false,
                    system_action varchar(100) NOT NULL DEFAULT 'NONE',
                    updated_by varchar(150),
                    updated_at timestamptz NOT NULL DEFAULT now(),
                    CONSTRAINT uq_alert_rules_site_code UNIQUE(client_id, site_id, code)
                );

                ALTER TABLE public.alert_rules
                    ADD COLUMN IF NOT EXISTS notify_roles boolean NOT NULL DEFAULT false;

                CREATE TABLE IF NOT EXISTS public.alert_rule_history (
                    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
                    client_id uuid NOT NULL,
                    site_id uuid NOT NULL,
                    code varchar(80) NOT NULL,
                    module varchar(40) NOT NULL,
                    changes_json text NOT NULL DEFAULT '[]',
                    changed_by varchar(150) NOT NULL,
                    changed_by_user_id uuid,
                    changed_at timestamptz NOT NULL DEFAULT now()
                );
                CREATE INDEX IF NOT EXISTS ix_alert_rule_history_site_module_at ON public.alert_rule_history(client_id, site_id, module, changed_at DESC);
                CREATE INDEX IF NOT EXISTS ix_alert_rule_history_site_at ON public.alert_rule_history(client_id, site_id, changed_at DESC);

                CREATE TABLE IF NOT EXISTS public.site_alert_settings (
                    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
                    client_id uuid NOT NULL,
                    site_id uuid NOT NULL,
                    time_zone_id varchar(100) NOT NULL DEFAULT 'Asia/Kolkata',
                    working_hours_start integer NOT NULL DEFAULT 6,
                    working_hours_end integer NOT NULL DEFAULT 22,
                    holidays_json text NOT NULL DEFAULT '[]',
                    restricted_zones_json text NOT NULL DEFAULT '[""RESTRICTED"",""SECLUDED"",""DARK""]',
                    hold_zones_json text NOT NULL DEFAULT '[""HOLD"",""HOLD_ZONE"",""CUSTOMS_HOLD"",""SEIZED""]',
                    device_offline_timeout_seconds integer NOT NULL DEFAULT 120,
                    escalation_contacts_json text NOT NULL DEFAULT '{{}}',
                    updated_by varchar(150),
                    updated_at timestamptz NOT NULL DEFAULT now(),
                    CONSTRAINT uq_site_alert_settings UNIQUE(client_id, site_id)
                );

                CREATE TABLE IF NOT EXISTS public.system_security_holds (
                    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
                    client_id uuid NOT NULL,
                    site_id uuid NOT NULL,
                    container_no varchar(30) NOT NULL,
                    triggered_by_alert_id uuid,
                    triggered_by_alert_number varchar(32),
                    trigger_alert_code varchar(80) NOT NULL,
                    hold_type varchar(50) NOT NULL DEFAULT 'SYSTEM_SECURITY_HOLD',
                    reason varchar(500) NOT NULL,
                    status varchar(20) NOT NULL DEFAULT 'ACTIVE',
                    placed_at timestamptz NOT NULL DEFAULT now(),
                    placed_by varchar(150) NOT NULL DEFAULT 'SYSTEM',
                    released_at timestamptz,
                    released_by varchar(150),
                    released_by_user_id uuid,
                    release_reference varchar(100),
                    release_reason varchar(500)
                );
                CREATE INDEX IF NOT EXISTS ix_security_holds_container ON public.system_security_holds(client_id, site_id, container_no, status);

                CREATE TABLE IF NOT EXISTS public.device_statuses (
                    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
                    client_id uuid NOT NULL,
                    site_id uuid NOT NULL,
                    device_id varchar(100) NOT NULL,
                    name varchar(150) NOT NULL,
                    type varchar(50) NOT NULL,
                    gate_or_equipment varchar(100) NOT NULL,
                    status varchar(30) NOT NULL DEFAULT 'Online',
                    health varchar(20) NOT NULL DEFAULT 'Good',
                    reading_json text,
                    last_seen_at timestamptz NOT NULL DEFAULT now(),
                    status_changed_at timestamptz NOT NULL DEFAULT now(),
                    reason varchar(500),
                    changed_by varchar(150),
                    maintenance_started_at timestamptz,
                    maintenance_ends_at timestamptz,
                    updated_at timestamptz NOT NULL DEFAULT now(),
                    CONSTRAINT uq_device_statuses_site_device UNIQUE(client_id, site_id, device_id)
                );

                CREATE TABLE IF NOT EXISTS public.device_status_history (
                    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
                    client_id uuid NOT NULL,
                    site_id uuid NOT NULL,
                    device_id varchar(100) NOT NULL,
                    previous_status varchar(30) NOT NULL,
                    new_status varchar(30) NOT NULL,
                    health varchar(20) NOT NULL,
                    started_at timestamptz NOT NULL DEFAULT now(),
                    ended_at timestamptz,
                    total_downtime_seconds bigint,
                    reason varchar(500),
                    changed_by varchar(150)
                );
                CREATE INDEX IF NOT EXISTS ix_device_status_history_device ON public.device_status_history(client_id, site_id, device_id, started_at DESC);

                CREATE TABLE IF NOT EXISTS public.notification_dispatch_logs (
                    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
                    alert_id uuid NOT NULL,
                    client_id uuid NOT NULL,
                    site_id uuid NOT NULL,
                    channel varchar(20) NOT NULL,
                    recipient varchar(250) NOT NULL,
                    subject varchar(300) NOT NULL,
                    status varchar(20) NOT NULL DEFAULT 'SENT',
                    error_message varchar(1000),
                    dispatched_at timestamptz NOT NULL DEFAULT now()
                );
                CREATE INDEX IF NOT EXISTS ix_notification_dispatch_alert ON public.notification_dispatch_logs(alert_id, dispatched_at DESC);

                CREATE TABLE IF NOT EXISTS public.custom_reports (
                    id varchar(64) PRIMARY KEY,
                    client_id uuid NOT NULL,
                    site_id uuid NOT NULL,
                    owner_user_id uuid NOT NULL,
                    name varchar(80) NOT NULL,
                    description varchar(500),
                    source varchar(64) NOT NULL,
                    cols_json text NOT NULL DEFAULT '[]',
                    period varchar(20) NOT NULL DEFAULT 'all',
                    date_from timestamptz,
                    date_to timestamptz,
                    rules_json text NOT NULL DEFAULT '[]',
                    group_bys_json text NOT NULL DEFAULT '[]',
                    chart varchar(20) NOT NULL DEFAULT 'none',
                    sort_by varchar(64) NOT NULL DEFAULT '',
                    asc_order boolean NOT NULL DEFAULT false,
                    format varchar(10) NOT NULL DEFAULT 'csv',
                    schedule varchar(30),
                    recipients_json text NOT NULL DEFAULT '[]',
                    created_by varchar(150) NOT NULL,
                    created_by_name varchar(150) NOT NULL,
                    created_at timestamptz NOT NULL DEFAULT now(),
                    updated_at timestamptz NOT NULL DEFAULT now(),
                    is_deleted boolean NOT NULL DEFAULT false
                );
                CREATE UNIQUE INDEX IF NOT EXISTS uq_custom_reports_site_owner_name
                    ON public.custom_reports(client_id, site_id, owner_user_id, lower(btrim(name)))
                    WHERE is_deleted = false;
                CREATE INDEX IF NOT EXISTS ix_custom_reports_scope
                    ON public.custom_reports(client_id, site_id, owner_user_id, updated_at DESC)
                    WHERE is_deleted = false;

                CREATE TABLE IF NOT EXISTS public.report_schedules (
                    id varchar(64) PRIMARY KEY,
                    client_id uuid NOT NULL,
                    site_id uuid NOT NULL,
                    name varchar(120) NOT NULL,
                    kind varchar(20) NOT NULL,
                    report varchar(120) NOT NULL,
                    report_name varchar(200) NOT NULL,
                    frequency varchar(20) NOT NULL,
                    time_hh_mm varchar(5) NOT NULL,
                    day integer NOT NULL DEFAULT 1,
                    timezone varchar(100) NOT NULL DEFAULT 'Asia/Kolkata',
                    format varchar(10) NOT NULL DEFAULT 'CSV',
                    recipients_json text NOT NULL DEFAULT '[]',
                    active boolean NOT NULL DEFAULT true,
                    last_run_at timestamptz,
                    last_run_status varchar(20),
                    next_run_at timestamptz,
                    created_by varchar(150) NOT NULL,
                    created_by_user_id uuid NOT NULL,
                    created_at timestamptz NOT NULL DEFAULT now(),
                    updated_at timestamptz NOT NULL DEFAULT now(),
                    is_deleted boolean NOT NULL DEFAULT false
                );
                CREATE INDEX IF NOT EXISTS ix_report_schedules_scope
                    ON public.report_schedules(client_id, site_id, updated_at DESC)
                    WHERE is_deleted = false;
                CREATE INDEX IF NOT EXISTS ix_report_schedules_due
                    ON public.report_schedules(next_run_at)
                    WHERE active = true AND is_deleted = false;

                CREATE TABLE IF NOT EXISTS public.report_delivery_logs (
                    id varchar(64) PRIMARY KEY,
                    schedule_id varchar(64) NOT NULL,
                    schedule_name varchar(120) NOT NULL,
                    client_id uuid NOT NULL,
                    site_id uuid NOT NULL,
                    kind varchar(20) NOT NULL,
                    report varchar(120) NOT NULL,
                    trigger varchar(20) NOT NULL,
                    scheduled_slot_utc timestamptz,
                    format varchar(10) NOT NULL,
                    row_count integer NOT NULL DEFAULT 0,
                    file_name varchar(255),
                    file_size_bytes bigint NOT NULL DEFAULT 0,
                    status varchar(20) NOT NULL DEFAULT 'PENDING',
                    mail_sent boolean NOT NULL DEFAULT false,
                    sent_count integer NOT NULL DEFAULT 0,
                    failed_count integer NOT NULL DEFAULT 0,
                    started_at timestamptz NOT NULL DEFAULT now(),
                    completed_at timestamptz,
                    duration_ms bigint NOT NULL DEFAULT 0,
                    error_message varchar(2000),
                    retry_count integer NOT NULL DEFAULT 0,
                    parent_log_id varchar(64),
                    triggered_by varchar(150) NOT NULL DEFAULT 'system'
                );
                CREATE UNIQUE INDEX IF NOT EXISTS uq_report_delivery_scheduled_slot
                    ON public.report_delivery_logs(schedule_id, scheduled_slot_utc)
                    WHERE trigger = 'SCHEDULED' AND scheduled_slot_utc IS NOT NULL;
                CREATE INDEX IF NOT EXISTS ix_report_delivery_logs_scope
                    ON public.report_delivery_logs(client_id, site_id, started_at DESC);
                CREATE INDEX IF NOT EXISTS ix_report_delivery_logs_schedule
                    ON public.report_delivery_logs(schedule_id, started_at DESC);

                CREATE TABLE IF NOT EXISTS public.report_delivery_recipients (
                    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
                    log_id varchar(64) NOT NULL REFERENCES public.report_delivery_logs(id) ON DELETE CASCADE,
                    email varchar(255) NOT NULL,
                    status varchar(20) NOT NULL DEFAULT 'PENDING',
                    sent_at timestamptz,
                    provider_message_id varchar(255),
                    error_message varchar(1000),
                    attempt_count integer NOT NULL DEFAULT 0
                );
                CREATE INDEX IF NOT EXISTS ix_report_delivery_recipients_log ON public.report_delivery_recipients(log_id);
                CREATE INDEX IF NOT EXISTS ix_report_delivery_recipients_email ON public.report_delivery_recipients(lower(email));
            ");
            await initTx.CommitAsync();
        }
    }
    catch (Exception ex)
    {
        var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
        logger.LogError(ex, "Alerts schema initialization failed.");
        throw;
    }
}

app.Run();

public partial class Program;
