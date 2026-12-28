using System.IO.Compression;
using CFS.Integration.Api.Authentication;
using CFS.Integration.Api.ExceptionHandling;
using CFS.Integration.Api.IntegrationSecurity;
using CFS.Integration.Application.Abstractions.Security;
using CFS.Integration.Application.Common.Behaviors;
using CFS.Integration.Application.GatePass.Command;
using CFS.Integration.Infrastructure;
using FastEndpoints;
using FastEndpoints.Swagger;
using MediatR;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.ResponseCompression;
using NSwag;

var builder = WebApplication.CreateBuilder(args);

builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = 5L * 1024 * 1024);

builder.Services
    .AddFastEndpoints()
    .SwaggerDocument(o =>
    {
        o.EnableJWTBearerAuth = false;
        o.DocumentSettings = s =>
        {
            s.Title = "CFS Integration API";
            s.Version = "v1";
            s.AddAuth("Bearer", new()
            {
                Type = OpenApiSecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT",
                Description = "CFS.Admin token for operations endpoints."
            });
            s.AddAuth("IntegrationApiKey", new()
            {
                Type = OpenApiSecuritySchemeType.ApiKey,
                Name = "X-Integration-Key",
                In = OpenApiSecurityApiKeyLocation.Header,
                Description = "Third-party integration API key. Also send X-Partner-Code."
            });
        };
    });

builder.Services.AddMediatR(c =>
    c.RegisterServicesFromAssemblyContaining<ReceiveGatePassBatchCommand>());

builder.Services.AddScoped<GatePassItemValidator>();
builder.Services.AddTransient(typeof(IPipelineBehavior<,>), typeof(ValidationBehavior<,>));

builder.Services.AddIntegrationInfrastructure(builder.Configuration);
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<IPartnerContextAccessor, PartnerContextAccessor>();
builder.Services.AddScoped<ApiExceptionMiddleware>();

var jwt = builder.Configuration.GetSection(JwtOptions.Section).Get<JwtOptions>()
          ?? throw new InvalidOperationException("Jwt configuration is missing.");
if (string.IsNullOrWhiteSpace(jwt.Issuer) || string.IsNullOrWhiteSpace(jwt.Audience))
    throw new InvalidOperationException("Jwt:Issuer and Jwt:Audience are required.");

var signingKey = JwtPublicKeyLoader.Load(jwt, builder.Environment);

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o =>
    {
        o.MapInboundClaims = false;
        o.TokenValidationParameters = JwtTokenValidationParametersFactory.Create(jwt, signingKey);
    });
builder.Services.AddAuthorization();

var corsOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(o => o.AddPolicy("CfsUi", p =>
{
    if (corsOrigins.Length == 0) return; // fail closed in production
    p.WithOrigins(corsOrigins).AllowAnyHeader().AllowAnyMethod();
}));

builder.Services.AddProblemDetails();
builder.Services.AddResponseCompression(o =>
{
    o.EnableForHttps = true;
    o.Providers.Add<BrotliCompressionProvider>();
    o.Providers.Add<GzipCompressionProvider>();
});
builder.Services.Configure<BrotliCompressionProviderOptions>(o => o.Level = CompressionLevel.Fastest);
builder.Services.Configure<GzipCompressionProviderOptions>(o => o.Level = CompressionLevel.Fastest);

var app = builder.Build();

app.Use(async (ctx, next) =>
{
    var correlationId = ctx.Request.Headers["X-Correlation-Id"].FirstOrDefault();
    if (!string.IsNullOrWhiteSpace(correlationId) && correlationId.Length <= 100)
        ctx.TraceIdentifier = correlationId;
    ctx.Response.Headers["X-Correlation-Id"] = ctx.TraceIdentifier;
    await next();
});

app.UseMiddleware<ApiExceptionMiddleware>();
app.UseResponseCompression();
app.UseCors("CfsUi");
app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<PartnerAuthenticationMiddleware>();

app.UseSwaggerGen();
app.UseFastEndpoints(c =>
{
    c.Endpoints.RoutePrefix = "api/v1";
    c.Serializer.Options.Converters.Add(new CFS.Integration.Api.Endpoints.GatePass.GatePassBatchRequestConverter());
});

app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = registration => registration.Tags.Contains("ready")
});

app.Run();

public partial class Program;
