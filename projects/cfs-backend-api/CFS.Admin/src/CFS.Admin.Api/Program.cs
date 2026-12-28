using System.IdentityModel.Tokens.Jwt;
using System.IO.Compression;
using System.Security.Claims;
using CFS.Admin.Api;
using CFS.Admin.Infrastructure.Security;
using CFS.Admin.Application;
using CFS.Admin.Application.Abstractions;
using CFS.Admin.Application.Authentication;
using CFS.Admin.Infrastructure;
using FastEndpoints;
using FastEndpoints.Swagger;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.Extensions.Caching.Memory;
using System.Threading.RateLimiting;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);

builder.Services
    .AddFastEndpoints()
    .SwaggerDocument(options =>
    {
        options.EnableJWTBearerAuth = true;
        options.ExcludeNonFastEndpoints = true;

        // Explicit endpoint tags are used so Swagger groups by business capability
        // instead of auto-tagging every /api/... route under a single "API" group.
        options.AutoTagPathSegmentIndex = 0;

        options.DocumentSettings = settings =>
        {
            settings.DocumentName = "v1";
            settings.Title = "CFS Admin API";
            settings.Version = "v1";
        };
    });

builder.Services.AddHttpContextAccessor();
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<IAccessTokenValidationCache, MemoryAccessTokenValidationCache>();
builder.Services.AddResponseCompression(o =>
{
    o.EnableForHttps = true;
    o.Providers.Add<BrotliCompressionProvider>();
    o.Providers.Add<GzipCompressionProvider>();
});
builder.Services.Configure<BrotliCompressionProviderOptions>(o => o.Level = CompressionLevel.Fastest);
builder.Services.Configure<GzipCompressionProviderOptions>(o => o.Level = CompressionLevel.Fastest);

builder.Services.AddScoped<CurrentUser>();
builder.Services.AddScoped<ICurrentUser>(
    sp => sp.GetRequiredService<CurrentUser>());

builder.Services.AddScoped<RequestContext>();
builder.Services.AddScoped<IRequestContext>(
    sp => sp.GetRequiredService<RequestContext>());


// ------------------------------------------------------------
// Authentication
// ------------------------------------------------------------

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer();

builder.Services
    .AddOptions<JwtBearerOptions>(
        JwtBearerDefaults.AuthenticationScheme)
    .Configure<
        IJwtValidationKeyProvider,
        Microsoft.Extensions.Options.IOptions<JwtOptions>>(
        (options, keyProvider, jwtOptions) =>
        {
            var jwt = jwtOptions.Value;

            // Keep JWT claim names exactly as issued:
            // sub, role, client_ids, site_ids, etc.
            options.MapInboundClaims = false;

            options.TokenValidationParameters =
                new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = jwt.Issuer,

                    ValidateAudience = true,
                    ValidAudience = jwt.Audience,

                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = keyProvider.ValidationKey,

                    ValidateLifetime = true,

                    ClockSkew = TimeSpan.FromSeconds(30),

                    NameClaimType =
                        JwtRegisteredClaimNames.UniqueName,

                    RoleClaimType =
                        ClaimTypes.Role
                };

            options.Events = new JwtBearerEvents
            {
                OnTokenValidated = async context =>
                {
                    var principal = context.Principal;

                    var sub =
                        principal?.FindFirstValue(
                            JwtRegisteredClaimNames.Sub)
                        ?? principal?.FindFirstValue(
                            ClaimTypes.NameIdentifier);

                    var tokenVersion =
                        principal?.FindFirstValue(
                            "token_version");

                    if (!Guid.TryParse(
                            sub,
                            out var userId)
                        ||
                        !int.TryParse(
                            tokenVersion,
                            out var version))
                    {
                        context.Fail(
                            "Invalid token identity.");

                        return;
                    }

                    Guid? clientId = null;
                    Guid? siteId = null;

                    var clientClaim =
                        principal?.FindFirstValue(
                            "client_id");

                    var siteClaim =
                        principal?.FindFirstValue(
                            "site_id");

                    if (!string.IsNullOrWhiteSpace(
                            clientClaim))
                    {
                        if (!Guid.TryParse(
                                clientClaim,
                                out var parsedClient))
                        {
                            context.Fail(
                                "Invalid client context.");

                            return;
                        }

                        clientId = parsedClient;
                    }

                    if (!string.IsNullOrWhiteSpace(
                            siteClaim))
                    {
                        if (!Guid.TryParse(
                                siteClaim,
                                out var parsedSite))
                        {
                            context.Fail(
                                "Invalid site context.");

                            return;
                        }

                        siteId = parsedSite;
                    }

                    var validator =
                        context.HttpContext
                            .RequestServices
                            .GetRequiredService<
                                IAccessTokenValidator>();

                    var result =
                        await validator.ValidateAsync(
                            new(
                                userId,
                                version,
                                clientId,
                                siteId,
                                context.HttpContext
                                    .Request.Path),
                            context.HttpContext
                                .RequestAborted);

                    if (!result.IsValid)
                    {
                        context.Fail(
                            result.Error
                            ?? "Token is no longer valid.");
                    }
                }
            };
        });

builder.Services.AddAuthorization();
builder.Services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();
builder.Services.AddScoped<IAuthorizationHandler, PermissionAuthorizationHandler>();


// ------------------------------------------------------------
// Exception handling
// ------------------------------------------------------------

builder.Services
    .AddExceptionHandler<ApplicationExceptionHandler>();

builder.Services.AddProblemDetails();


// ------------------------------------------------------------
// CORS
// ------------------------------------------------------------

builder.Services.AddCors(options =>
{
    options.AddPolicy(
        "cfs",
        policy =>
        {
            var origins =
                builder.Configuration
                    .GetSection(
                        "Cors:AllowedOrigins")
                    .Get<string[]>()?
                    .Select(o =>
                        o.Trim()
                            .TrimEnd('/'))
                    .Where(o =>
                        !string.IsNullOrWhiteSpace(o))
                    .ToArray()
                ?? Array.Empty<string>();

            if (origins.Length > 0)
            {
                policy
                    .WithOrigins(origins)
                    .AllowAnyHeader()
                    .AllowAnyMethod()
                    .AllowCredentials();
            }
            else
            {
                policy
                    .SetIsOriginAllowed(_ => true)
                    .AllowAnyHeader()
                    .AllowAnyMethod()
                    .AllowCredentials();
            }
        });
});


// ------------------------------------------------------------
// Health checks
// ------------------------------------------------------------

// Database check is tagged "ready" so AKS readiness can test
// dependencies while liveness checks only the application process.
builder.Services
    .AddHealthChecks()
    .AddDbContextCheck<AdminDbContext>(
        name: "database",
        tags: new[] { "ready" });


// ------------------------------------------------------------
// Rate limiting
// ------------------------------------------------------------

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    options.AddPolicy("auth", httpContext =>
    {
        var rawIp = httpContext.Request.Headers["X-Forwarded-For"].FirstOrDefault()
            ?? httpContext.Connection.RemoteIpAddress?.ToString()
            ?? "anonymous";

        var clientIp = rawIp.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault() ?? "anonymous";

        return RateLimitPartition.GetFixedWindowLimiter(
            clientIp,
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 120,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 10
            });
    });
});


var app = builder.Build();

var logger =
    app.Services
        .GetRequiredService<
            ILogger<Program>>();


// ------------------------------------------------------------
// Production configuration checks
// ------------------------------------------------------------

if (!app.Environment.IsDevelopment())
{
    var jwt =
        app.Configuration
            .GetSection("Jwt")
            .Get<JwtOptions>()
        ?? new JwtOptions();

    if (!string.IsNullOrWhiteSpace(
            jwt.PrivateKeyPath)
        &&
        jwt.PrivateKeyPath.Contains(
            "dev-private",
            StringComparison.OrdinalIgnoreCase))
    {
        logger.LogWarning(
            "Security Notice: Application is running in a non-development environment " +
            "with a development JWT private key path. " +
            "Configure a production signing key through Azure Key Vault or another secure secret source.");
    }

    var smtp =
        app.Configuration
            .GetSection("Smtp")
            .Get<SmtpOptions>()
        ?? new SmtpOptions();

    if (string.IsNullOrWhiteSpace(
            smtp.Host))
    {
        logger.LogWarning(
            "SMTP configuration is missing. Password reset emails will fail " +
            "until production SMTP configuration is supplied.");
    }

    var configuredOrigins =
        app.Configuration
            .GetSection("Cors:AllowedOrigins")
            .Get<string[]>();

    if (configuredOrigins is null || configuredOrigins.Length == 0)
    {
        var singleValue = app.Configuration["Cors:AllowedOrigins"];
        if (!string.IsNullOrWhiteSpace(singleValue))
        {
            configuredOrigins = singleValue.Split(
                new[] { ',', ';' },
                StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        }
    }

    var distinctOrigins = (configuredOrigins ?? Array.Empty<string>())
        .Select(o => o.Trim().TrimEnd('/'))
        .Where(o => !string.IsNullOrWhiteSpace(o))
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToArray();

    if (distinctOrigins.Length == 0)
    {
        logger.LogWarning(
            "Security Notice: No CORS allowed origins are configured in production. " +
            "Any origin will be permitted.");
    }
    else
    {
        logger.LogInformation(
            "CORS policy configured with allowed origins: {Origins}",
            string.Join(", ", distinctOrigins));
    }
}


// ------------------------------------------------------------
// HTTP pipeline
// ------------------------------------------------------------

app.UseExceptionHandler();
app.UseResponseCompression();

// Keep Swagger available as in your existing solution.
app.UseSwaggerGen();

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.UseHttpsRedirection();

app.UseCors("cfs");

app.UseRateLimiter();

app.UseAuthentication();

app.UseAuthorization();

app.UseFastEndpoints();


// ------------------------------------------------------------
// Health endpoints
// ------------------------------------------------------------

// Liveness:
// Only verifies that the ASP.NET Core application is alive.
// PostgreSQL failure should NOT cause Kubernetes to restart the pod.
app.MapHealthChecks(
    "/health/live",
    new HealthCheckOptions
    {
        Predicate = _ => false
    });

// Readiness:
// Includes checks tagged "ready", currently PostgreSQL.
app.MapHealthChecks(
    "/health/ready",
    new HealthCheckOptions
    {
        Predicate =
            registration =>
                registration.Tags.Contains(
                    "ready")
    });

// Preserve your original endpoint for compatibility.
app.MapHealthChecks("/health");


// ------------------------------------------------------------
// Database initialization
// ------------------------------------------------------------

try
{
    await app.Services
        .InitializeAdminDatabaseAsync(
            app.Configuration,
            app.Lifetime
                .ApplicationStopping);
}
catch (Exception ex)
{
    logger.LogError(
        ex,
        "Failed to initialize or migrate database on startup. " +
        "Verify database connection string and server accessibility.");
}


app.Run();


public partial class Program;

internal sealed class MemoryAccessTokenValidationCache(IMemoryCache cache) : IAccessTokenValidationCache
{
    private static readonly TimeSpan ValidTtl = TimeSpan.FromSeconds(10);

    public bool TryGetValid(AccessTokenValidationRequest request, out AccessTokenValidationResult? result)
        => cache.TryGetValue(BuildKey(request), out result);

    public void SetValid(AccessTokenValidationRequest request, AccessTokenValidationResult result)
    {
        if (result.IsValid)
        {
            cache.Set(BuildKey(request), result, ValidTtl);
        }
    }

    private static string BuildKey(AccessTokenValidationRequest r)
        => $"atv:{r.UserId:N}:{r.TokenVersion}:{r.ClientId?.ToString("N") ?? "-"}:{r.SiteId?.ToString("N") ?? "-"}";
}