using CFS.Gate.Api.Authentication;
using CFS.Gate.Api.Authorization;
using CFS.Gate.Api.ExceptionHandling;
using CFS.Gate.Api.Hubs;
using CFS.Gate.Application.Abstractions.Security;
using CFS.Gate.Application.Abstractions.Services;
using CFS.Gate.Application.Common.Behaviors;
using CFS.Gate.Application.Common.Security;
using CFS.Gate.Application.Devices.Command;
using CFS.Gate.Application.Devices.Query;
using CFS.Gate.Application.Features.GatePasses.Queries.GetGatePasses;
using CFS.Gate.Application.GateEvents.Command;
using CFS.Gate.Application.Inventory.Commands;
using CFS.Gate.Application.Inventory.Queries;
using CFS.Gate.Application.Inventory.Validators;
using CFS.Gate.Application.Reports.Query;
using CFS.Gate.Application.Visits.Query;
using CFS.Gate.Infrastructure;
using CFS.Gate.Infrastructure.Data;
using FastEndpoints;
using FastEndpoints.Swagger;
using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.EntityFrameworkCore;
using NSwag;
using System.IO.Compression;

var builder = WebApplication.CreateBuilder(args);

builder.WebHost.ConfigureKestrel(options =>
    options.Limits.MaxRequestBodySize = 75L * 1024 * 1024);

builder.Services
    .AddFastEndpoints()
    .SwaggerDocument(options =>
    {
        options.EnableJWTBearerAuth = false;

        options.DocumentSettings = settings =>
        {
            settings.Title = "CFS Gate & Inventory API";
            settings.Version = "v1";

            settings.AddAuth("Bearer", new()
            {
                Type = OpenApiSecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT",
                Description = "Paste the CFS.Admin access token here."
            });
        };
    });

builder.Services.AddMediatR(config =>
    config.RegisterServicesFromAssemblyContaining<CreateGateEventCommand>());

builder.Services.AddScoped<IValidator<CreateGateEventCommand>, CreateGateEventValidator>();
builder.Services.AddScoped<IValidator<AttachGateEventImagesCommand>, AttachGateEventImagesValidator>();
builder.Services.AddScoped<IValidator<CorrectGateEventContainerCommand>, CorrectGateEventContainerValidator>();
builder.Services.AddScoped<IValidator<GetVisitQuery>, GetVisitValidator>();
builder.Services.AddScoped<IValidator<SearchVisitsQuery>, SearchVisitsValidator>();
builder.Services.AddScoped<IValidator<GetVisitTabCountsQuery>, GetVisitTabCountsValidator>();
builder.Services.AddScoped<IValidator<GetGatePassesQuery>, GetGatePassesQueryValidator>();
builder.Services.AddScoped<IValidator<GetGateMovementReportQuery>, GetGateMovementReportValidator>();
builder.Services.AddScoped<IValidator<RegisterDeviceCommand>, RegisterDeviceValidator>();
builder.Services.AddScoped<IValidator<RecordDeviceEventCommand>, RecordDeviceEventValidator>();
builder.Services.AddScoped<IValidator<GetDeviceEventsQuery>, GetDeviceEventsValidator>();

// Inventory Validators
builder.Services.AddScoped<IValidator<GetInventoryContainersQuery>, GetInventoryContainersValidator>();
builder.Services.AddScoped<IValidator<MoveContainerCommand>, MoveContainerValidator>();
builder.Services.AddScoped<IValidator<CreateContainerHoldCommand>, CreateContainerHoldValidator>();
builder.Services.AddScoped<IValidator<AddContainerCommand>, AddContainerValidator>();
builder.Services.AddScoped<IValidator<UploadContainerDocumentCommand>, UploadContainerDocumentValidator>();
builder.Services.AddScoped<IValidator<CreateSavedFilterCommand>, CreateSavedFilterValidator>();

builder.Services.AddTransient(typeof(IPipelineBehavior<,>), typeof(ValidationBehavior<,>));

builder.Services.AddGateInfrastructure(builder.Configuration);
builder.Services.AddHttpContextAccessor();

builder.Services
    .AddOptions<GateAuthorizationOptions>()
    .Bind(builder.Configuration.GetSection(GateAuthorizationOptions.Section))
    .Validate(
        authorization => AllPermissionsAreKnown(authorization),
        "Authorization contains one or more unknown Gate permissions.")
    .ValidateOnStart();

builder.Services.AddScoped<IRequestContextAccessor, HttpRequestContextAccessor>();
builder.Services.AddScoped<ApiExceptionMiddleware>();

var jwt = builder.Configuration
    .GetSection(JwtOptions.Section)
    .Get<JwtOptions>()
    ?? throw new InvalidOperationException("Jwt configuration is missing.");

var issuerSigningKeys = JwtPublicKeyLoader.LoadAll(jwt, builder.Environment);

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        // Preserve the exact claim names emitted by CFS.Admin.
        options.MapInboundClaims = false;

        options.TokenValidationParameters =
            JwtTokenValidationParametersFactory.Create(jwt, issuerSigningKeys);

        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var accessToken = context.Request.Query["access_token"].FirstOrDefault();
                var path = context.HttpContext.Request.Path;
                if (!string.IsNullOrWhiteSpace(accessToken)
                    && path.StartsWithSegments("/api/v1/gate/hub", StringComparison.OrdinalIgnoreCase))
                {
                    context.Token = accessToken;
                }

                return Task.CompletedTask;
            },
            OnAuthenticationFailed = context =>
            {
                var logger = context.HttpContext.RequestServices
                    .GetRequiredService<ILoggerFactory>()
                    .CreateLogger("CFS.Gate.Authentication");

                logger.LogWarning(
                    context.Exception,
                    "CFS.Admin JWT authentication failed. CorrelationId: {CorrelationId}",
                    context.HttpContext.TraceIdentifier);

                return Task.CompletedTask;
            },
            OnChallenge = context =>
            {
                var logger = context.HttpContext.RequestServices
                    .GetRequiredService<ILoggerFactory>()
                    .CreateLogger("CFS.Gate.Authentication");

                logger.LogInformation(
                    "JWT challenge returned for request {Method} {Path}. CorrelationId: {CorrelationId}",
                    context.Request.Method,
                    context.Request.Path,
                    context.HttpContext.TraceIdentifier);

                return Task.CompletedTask;
            }
        };
    });

builder.Services.AddAuthorization();

// Configure SignalR
var signalRBuilder = builder.Services.AddSignalR(o =>
{
    o.EnableDetailedErrors = builder.Environment.IsDevelopment();
});

// Enable Azure SignalR when configured
var useAzureSignalR = builder.Configuration
    .GetValue<bool>("SignalR:UseAzure");

if (useAzureSignalR)
{
    var azureSignalRConnectionString =
        builder.Configuration["Azure:SignalR:ConnectionString"];

    if (string.IsNullOrWhiteSpace(azureSignalRConnectionString))
    {
        throw new InvalidOperationException(
            "Azure SignalR is enabled but the connection string is missing.");
    }

    signalRBuilder.AddAzureSignalR(options =>
    {
        options.ConnectionString = azureSignalRConnectionString;
        options.ApplicationName = "cfsgate";
    });
}

builder.Services.AddSingleton<IGateEventNotifier, SignalRGateEventNotifier>();
builder.Services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();
builder.Services.AddScoped<IAuthorizationHandler, PermissionAuthorizationHandler>();

var corsOrigins = (builder.Configuration
    .GetSection("Cors:AllowedOrigins")
    .Get<string[]>() ?? [])
    .Where(x => !string.IsNullOrWhiteSpace(x))
    .Select(x => x.Trim().TrimEnd('/'))
    .Distinct(StringComparer.OrdinalIgnoreCase)
    .ToArray();

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownNetworks.Clear();
    options.KnownProxies.Clear();
});

builder.Services.AddCors(options =>
{
    void ConfigureCfsCors(Microsoft.AspNetCore.Cors.Infrastructure.CorsPolicyBuilder policy)
    {
        if (builder.Environment.IsDevelopment() || corsOrigins.Length == 0)
        {
            policy.SetIsOriginAllowed(_ => true)
                .AllowAnyHeader()
                .AllowAnyMethod()
                .WithExposedHeaders("X-Correlation-Id")
                .AllowCredentials();
        }
        else
        {
            policy.WithOrigins(corsOrigins)
                .AllowAnyHeader()
                .AllowAnyMethod()
                .WithExposedHeaders("X-Correlation-Id")
                .AllowCredentials();
        }
    }

    options.AddDefaultPolicy(ConfigureCfsCors);
    options.AddPolicy("CfsUi", ConfigureCfsCors);
});

builder.Services.AddProblemDetails();
builder.Services.AddResponseCompression(options =>
{
    options.EnableForHttps = true;
    options.Providers.Add<BrotliCompressionProvider>();
    options.Providers.Add<GzipCompressionProvider>();
});
builder.Services.Configure<BrotliCompressionProviderOptions>(options =>
    options.Level = CompressionLevel.Fastest);
builder.Services.Configure<GzipCompressionProviderOptions>(options =>
    options.Level = CompressionLevel.Fastest);

var app = builder.Build();

// Ensure public.device table exists on startup so external edge device telemetry succeeds immediately
using (var scope = app.Services.CreateScope())
{
    try
    {
        var db = scope.ServiceProvider.GetRequiredService<GateDbContext>();
        await db.Database.ExecuteSqlRawAsync(@"
            CREATE TABLE IF NOT EXISTS public.device (
                id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
                client_id uuid NOT NULL,
                site_id uuid NOT NULL,
                event_id varchar(100) NOT NULL,
                device_id varchar(100) NOT NULL,
                location varchar(30) NOT NULL,
                total_cameras integer NOT NULL,
                cameras_on integer NOT NULL,
                cameras_off integer NOT NULL,
                cameras_json jsonb NOT NULL DEFAULT '[]'::jsonb,
                timestamp timestamptz NOT NULL,
                received_at timestamptz NOT NULL DEFAULT now(),
                CONSTRAINT uq_device_tenant_event UNIQUE (client_id, site_id, event_id),
                CONSTRAINT ck_device_camera_counts CHECK (total_cameras >= 0 AND cameras_on >= 0 AND cameras_off >= 0)
            );
            ALTER TABLE public.device
                DROP COLUMN IF EXISTS camera_id,
                DROP COLUMN IF EXISTS camera_name,
                DROP COLUMN IF EXISTS camera_ip,
                DROP COLUMN IF EXISTS status,
                DROP COLUMN IF EXISTS event;
            CREATE INDEX IF NOT EXISTS ix_device_site_device_timestamp
                ON public.device (client_id, site_id, device_id, timestamp DESC);
            CREATE INDEX IF NOT EXISTS ix_device_site_location_timestamp
                ON public.device (client_id, site_id, location, timestamp DESC);
        ");
    }
    catch (Exception ex)
    {
        var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
        logger.LogWarning(ex, "Could not run automatic schema initialization for public.device on startup.");
    }

    try
    {
        var db = scope.ServiceProvider.GetRequiredService<GateDbContext>();
        await db.Database.ExecuteSqlRawAsync(@"
            ALTER TABLE public.visits
                ADD COLUMN IF NOT EXISTS gate_status varchar(20) NOT NULL DEFAULT 'Active',
                ADD COLUMN IF NOT EXISTS reviewed_by_user_name varchar(150),
                ADD COLUMN IF NOT EXISTS driver_mobile varchar(50),
                ADD COLUMN IF NOT EXISTS transporter varchar(150);
            ALTER TABLE public.visits
                ALTER COLUMN review_status DROP DEFAULT;
            CREATE INDEX IF NOT EXISTS ix_visits_client_site_gate_status
                ON public.visits (client_id, site_id, gate_status);

            ALTER TABLE public.gate_events
                ADD COLUMN IF NOT EXISTS gate_status varchar(20);

            ALTER TABLE public.visit_audits
                ADD COLUMN IF NOT EXISTS previous_status varchar(20),
                ADD COLUMN IF NOT EXISTS new_status varchar(20),
                ADD COLUMN IF NOT EXISTS container_number varchar(20),
                ADD COLUMN IF NOT EXISTS client_updated_at timestamptz,
                ADD COLUMN IF NOT EXISTS client_updated_by varchar(150),
                ADD COLUMN IF NOT EXISTS source varchar(30);
        ");
    }
    catch (Exception ex)
    {
        var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
        logger.LogWarning(ex, "Could not run automatic schema initialization for visits.gate_status and visit_audits on startup.");
    }

    try
    {
        var db = scope.ServiceProvider.GetRequiredService<GateDbContext>();
        await db.Database.ExecuteSqlRawAsync(@"
            CREATE TABLE IF NOT EXISTS public.high_risk_containers (
                id UUID PRIMARY KEY,
                site_id UUID NOT NULL,
                client_id UUID NULL,
                container_no VARCHAR(32) NOT NULL,
                category VARCHAR(64) NOT NULL,
                subject VARCHAR(200) NULL,
                emails_json JSONB NOT NULL DEFAULT '[]'::jsonb,
                notes VARCHAR(500) NULL,
                is_active BOOLEAN NOT NULL DEFAULT TRUE,
                created_by VARCHAR(120) NOT NULL,
                created_at TIMESTAMPTZ NOT NULL,
                updated_at TIMESTAMPTZ NOT NULL,
                removed_by VARCHAR(120) NULL,
                removed_at TIMESTAMPTZ NULL,
                CONSTRAINT uq_high_risk_containers_site_container UNIQUE (site_id, container_no)
            );
            CREATE INDEX IF NOT EXISTS ix_high_risk_containers_site_active
                ON public.high_risk_containers (site_id, is_active, created_at DESC);

            CREATE TABLE IF NOT EXISTS public.high_risk_container_logs (
                id UUID PRIMARY KEY,
                high_risk_id UUID NOT NULL REFERENCES public.high_risk_containers(id) ON DELETE CASCADE,
                site_id UUID NOT NULL,
                container_no VARCHAR(32) NOT NULL,
                action VARCHAR(64) NOT NULL,
                event_type VARCHAR(64) NULL,
                performed_by VARCHAR(120) NOT NULL,
                details TEXT NOT NULL,
                mail_sent BOOLEAN NULL,
                created_at TIMESTAMPTZ NOT NULL
            );
            CREATE INDEX IF NOT EXISTS ix_high_risk_logs_site_container_created
                ON public.high_risk_container_logs (site_id, container_no, created_at DESC);
            CREATE INDEX IF NOT EXISTS ix_high_risk_logs_high_risk_created
                ON public.high_risk_container_logs (high_risk_id, created_at DESC);

            CREATE TABLE IF NOT EXISTS public.high_risk_alert_deliveries (
                id UUID PRIMARY KEY,
                high_risk_id UUID NOT NULL REFERENCES public.high_risk_containers(id) ON DELETE CASCADE,
                site_id UUID NOT NULL,
                container_no VARCHAR(32) NOT NULL,
                event_type VARCHAR(64) NOT NULL,
                event_at TIMESTAMPTZ NOT NULL,
                status VARCHAR(24) NOT NULL,
                recipients_json JSONB NOT NULL DEFAULT '[]'::jsonb,
                error_message TEXT NULL,
                created_at TIMESTAMPTZ NOT NULL
            );
            CREATE INDEX IF NOT EXISTS ix_high_risk_deliveries_site_status_event
                ON public.high_risk_alert_deliveries (site_id, status, event_at DESC);
            CREATE INDEX IF NOT EXISTS ix_high_risk_deliveries_site_container_event
                ON public.high_risk_alert_deliveries (site_id, container_no, event_at DESC);
        ");
    }
    catch (Exception ex)
    {
        var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
        logger.LogWarning(ex, "Could not run automatic schema initialization for high_risk tables on startup.");
    }
}

app.UseForwardedHeaders();
app.UseResponseCompression();
app.UseCors("CfsUi");

app.Use(async (context, next) =>
{
    var incomingCorrelationId =
        context.Request.Headers["X-Correlation-Id"].FirstOrDefault();

    if (!string.IsNullOrWhiteSpace(incomingCorrelationId)
        && incomingCorrelationId.Length <= 100)
    {
        context.TraceIdentifier = incomingCorrelationId;
    }

    context.Response.Headers["X-Correlation-Id"] = context.TraceIdentifier;
    await next();
});

// Transparent route rewrite for /api/inventory and /inventory base path compatibility
app.Use(async (context, next) =>
{
    var path = context.Request.Path.Value;
    if (!string.IsNullOrEmpty(path))
    {
        if (path.StartsWith("/api/inventory/", StringComparison.OrdinalIgnoreCase))
        {
            context.Request.Path = "/api/v1" + path;
        }
        else if (path.StartsWith("/inventory/api/v1/", StringComparison.OrdinalIgnoreCase))
        {
            var suffix = path.Substring("/inventory/api/v1/".Length);
            context.Request.Path = suffix.StartsWith("inventory/", StringComparison.OrdinalIgnoreCase)
                ? "/api/v1/" + suffix
                : "/api/v1/inventory/" + suffix;
        }
        else if (path.StartsWith("/inventory/", StringComparison.OrdinalIgnoreCase) && !path.StartsWith("/inventory/api/", StringComparison.OrdinalIgnoreCase))
        {
            var suffix = path.Substring("/inventory/".Length);
            context.Request.Path = suffix.StartsWith("inventory/", StringComparison.OrdinalIgnoreCase)
                ? "/api/v1/" + suffix
                : "/api/v1/inventory/" + suffix;
        }
    }
    await next();
});

app.UseMiddleware<ApiExceptionMiddleware>();

// Enable Swagger documentation UI in all environments
app.UseSwaggerGen();

if (!app.Environment.IsDevelopment() && builder.Configuration.GetValue<bool>("HttpsRedirection:Enabled"))
{
    app.UseHttpsRedirection();
}
app.UseMiddleware<GateSignalRScopeMiddleware>();
app.Use(async (context, next) =>
{
    if ((HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method))
        && context.Request.Path.StartsWithSegments("/api/v1", StringComparison.OrdinalIgnoreCase))
    {
        context.Response.OnStarting(() =>
        {
            if (!context.Response.Headers.ContainsKey(Microsoft.Net.Http.Headers.HeaderNames.CacheControl))
            {
                context.Response.Headers.CacheControl = "no-store, no-cache, must-revalidate";
                context.Response.Headers.Pragma = "no-cache";
                context.Response.Headers.Expires = "0";
            }

            return Task.CompletedTask;
        });
    }

    await next();
});
app.UseAuthentication();
app.UseAuthorization();

app.UseFastEndpoints(config =>
    config.Endpoints.RoutePrefix = "api/v1");
app.MapHub<GateUpdatesHub>("/api/v1/gate/hub").RequireCors("CfsUi");

app.MapHealthChecks("/health/live", new HealthCheckOptions
{
    Predicate = _ => false
});

app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = registration => registration.Tags.Contains("ready")
});

app.Run();

static bool AllPermissionsAreKnown(GateAuthorizationOptions? authorization)
{
    if (authorization is null)
        return true;

    var rolePerms = authorization.RolePermissions is not null
        ? authorization.RolePermissions.Values.SelectMany(x => x ?? [])
        : Enumerable.Empty<string>();

    IEnumerable<string> configured = (authorization.SystemAdminPermissions ?? [])
        .Concat(authorization.ClientAdminPermissions ?? [])
        .Concat(authorization.SiteAdminPermissions ?? [])
        .Concat(authorization.UserPermissions ?? [])
        .Concat(rolePerms);

    return configured.All(GatePermissions.All.Contains);
}

public partial class Program;
