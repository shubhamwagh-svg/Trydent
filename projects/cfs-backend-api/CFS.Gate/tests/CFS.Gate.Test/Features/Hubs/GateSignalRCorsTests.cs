using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text.Encodings.Web;
using CFS.Gate.Api.Authorization;
using CFS.Gate.Api.Hubs;
using CFS.Gate.Application.Abstractions.Security;
using CFS.Gate.Application.Abstractions.Services;
using CFS.Gate.Application.Common.Security;
using CFS.Gate.Application.Features.GatePasses.Commands;
using CFS.Gate.Application.Inventory.HighRisk;
using FastEndpoints;
using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit;

namespace CFS.Gate.Test.Features.Hubs;

public sealed class GateSignalRCorsTests
{
    [Fact]
    public async Task ProductionCorsAndSignalRNegotiate_AllowUiOriginsWithSignalRHeadersAndReturn200OnAuth()
    {
        var clientId = Guid.Parse("01a0b4b8-9eea-76b2-9c67-b6351b71016f");
        var siteId = Guid.Parse("01a0b4b9-9c2b-7ac0-8426-b4410df8164c");

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = "Production"
        });
        builder.WebHost.UseUrls("http://127.0.0.1:0");

        string[] corsOrigins =
        [
            "http://localhost:4200",
            "https://icy-grass-066c5d100.2.azurestaticapps.net",
            "https://smartyard.prosperinfotech.com",
            "https://cfs.prosperinfotech.com"
        ];

        builder.Services.AddFastEndpoints(o => o.Assemblies = [typeof(GateUpdatesHub).Assembly]);
        builder.Services.AddSingleton<ISender, NoOpSender>();
        builder.Services.AddSingleton<IHighRiskActivityTriggerService, NoOpTriggerService>();
        builder.Services.AddScoped<IRequestContextAccessor>(_ => new FakeContextAccessor(clientId, siteId));
        builder.Services.AddAuthentication("TestBearer")
            .AddScheme<AuthenticationSchemeOptions, TestBearerHandler>("TestBearer", _ => { });
        builder.Services.AddAuthorization();
        builder.Services.AddSignalR();

        builder.Services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.KnownNetworks.Clear();
            options.KnownProxies.Clear();
        });

        builder.Services.AddCors(options =>
        {
            void Configure(CorsPolicyBuilder policy)
            {
                policy.WithOrigins(corsOrigins)
                    .AllowAnyHeader()
                    .AllowAnyMethod()
                    .WithExposedHeaders("X-Correlation-Id")
                    .AllowCredentials();
            }

            options.AddDefaultPolicy(Configure);
            options.AddPolicy("CfsUi", Configure);
        });

        await using var app = builder.Build();
        app.UseForwardedHeaders();
        app.UseCors("CfsUi");
        if (!app.Environment.IsDevelopment() && builder.Configuration.GetValue<bool>("HttpsRedirection:Enabled"))
        {
            app.UseHttpsRedirection();
        }
        app.UseMiddleware<GateSignalRScopeMiddleware>();
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseFastEndpoints(config =>
        {
            config.Endpoints.RoutePrefix = "api/v1";
            // Prevent mutating FluentValidation's global PropertyNameResolver to camelCase during parallel tests
            config.Validation.UsePropertyNamingPolicy = false;
        });
        app.MapHub<GateUpdatesHub>("/api/v1/gate/hub").RequireCors("CfsUi");

        await app.StartAsync();
        try
        {
            var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
            using var http = new HttpClient { BaseAddress = new Uri(address) };
            var negotiatePath = $"/api/v1/gate/hub/negotiate?clientId={clientId}&siteId={siteId}&negotiateVersion=1";

            // 1. Preflight OPTIONS from smartyard.prosperinfotech.com with all SignalR headers
            using var optProd = new HttpRequestMessage(HttpMethod.Options, negotiatePath);
            optProd.Headers.TryAddWithoutValidation("Origin", "https://smartyard.prosperinfotech.com");
            optProd.Headers.TryAddWithoutValidation("Access-Control-Request-Method", "POST");
            optProd.Headers.TryAddWithoutValidation("Access-Control-Request-Headers", "authorization,x-requested-with,x-signalr-user-agent");
            optProd.Headers.TryAddWithoutValidation("X-Forwarded-Proto", "https");

            using var resProd = await http.SendAsync(optProd);
            Assert.Equal(HttpStatusCode.NoContent, resProd.StatusCode);
            Assert.Equal("https://smartyard.prosperinfotech.com", resProd.Headers.GetValues("Access-Control-Allow-Origin").Single());
            Assert.Equal("true", resProd.Headers.GetValues("Access-Control-Allow-Credentials").Single());
            var allowedHeaders = string.Join(",", resProd.Headers.GetValues("Access-Control-Allow-Headers"));
            Assert.Contains("x-signalr-user-agent", allowedHeaders, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("x-requested-with", allowedHeaders, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("authorization", allowedHeaders, StringComparison.OrdinalIgnoreCase);

            // 2. Preflight OPTIONS from localhost:4200
            using var optLocal = new HttpRequestMessage(HttpMethod.Options, negotiatePath);
            optLocal.Headers.TryAddWithoutValidation("Origin", "http://localhost:4200");
            optLocal.Headers.TryAddWithoutValidation("Access-Control-Request-Method", "POST");
            optLocal.Headers.TryAddWithoutValidation("Access-Control-Request-Headers", "authorization,x-requested-with,x-signalr-user-agent");

            using var resLocal = await http.SendAsync(optLocal);
            Assert.Equal(HttpStatusCode.NoContent, resLocal.StatusCode);
            Assert.Equal("http://localhost:4200", resLocal.Headers.GetValues("Access-Control-Allow-Origin").Single());
            Assert.Equal("true", resLocal.Headers.GetValues("Access-Control-Allow-Credentials").Single());

            // 3. Disallowed origin gets no Access-Control-Allow-Origin
            using var optEvil = new HttpRequestMessage(HttpMethod.Options, negotiatePath);
            optEvil.Headers.TryAddWithoutValidation("Origin", "https://evil.example.com");
            optEvil.Headers.TryAddWithoutValidation("Access-Control-Request-Method", "POST");
            using var resEvil = await http.SendAsync(optEvil);
            Assert.False(resEvil.Headers.Contains("Access-Control-Allow-Origin"));

            // 4. POST /negotiate unauthenticated returns 401 (NOT 404) WITH CORS headers
            using var unauthPost = new HttpRequestMessage(HttpMethod.Post, negotiatePath);
            unauthPost.Headers.TryAddWithoutValidation("Origin", "https://smartyard.prosperinfotech.com");
            using var unauthRes = await http.SendAsync(unauthPost);
            Assert.Equal(HttpStatusCode.Unauthorized, unauthRes.StatusCode);
            Assert.Equal("https://smartyard.prosperinfotech.com", unauthRes.Headers.GetValues("Access-Control-Allow-Origin").Single());

            // 5. POST /negotiate authenticated succeeds with connectionToken & CORS headers
            using var authPost = new HttpRequestMessage(HttpMethod.Post, negotiatePath);
            authPost.Headers.TryAddWithoutValidation("Origin", "https://smartyard.prosperinfotech.com");
            authPost.Headers.Authorization = new AuthenticationHeaderValue("TestBearer", "valid");
            using var authRes = await http.SendAsync(authPost);
            Assert.Equal(HttpStatusCode.OK, authRes.StatusCode);
            Assert.Equal("https://smartyard.prosperinfotech.com", authRes.Headers.GetValues("Access-Control-Allow-Origin").Single());
            Assert.Equal("true", authRes.Headers.GetValues("Access-Control-Allow-Credentials").Single());
            var body = await authRes.Content.ReadAsStringAsync();
            Assert.Contains("connectionToken", body, StringComparison.OrdinalIgnoreCase);

            // Ensure UseFastEndpoints did not overwrite FluentValidation's global PropertyNameResolver
            var resolvedGateTypeProp = ValidatorOptions.Global.PropertyNameResolver(
                typeof(ProcessGatePassCommand),
                typeof(ProcessGatePassCommand).GetProperty(nameof(ProcessGatePassCommand.GateType))!,
                null);
            Assert.Equal(nameof(ProcessGatePassCommand.GateType), resolvedGateTypeProp);
        }
        finally
        {
            await app.StopAsync();
        }
    }

    private sealed class TestBearerHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!Request.Headers.TryGetValue("Authorization", out var header) || string.IsNullOrWhiteSpace(header))
            {
                return Task.FromResult(AuthenticateResult.NoResult());
            }

            var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", Guid.NewGuid().ToString())], "TestBearer"));
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, "TestBearer")));
        }
    }

    private sealed class FakeContextAccessor(Guid clientId, Guid siteId) : IRequestContextAccessor
    {
        private readonly RequestContext _ctx = new(Guid.NewGuid(), clientId, siteId);
        public RequestContext GetRequiredContext(string permission) => _ctx;
        public IReadOnlyList<RequestContext> GetRequiredTokenContexts(string permission) => [_ctx];
        public string GetUserName() => "gate-op";
    }

    private sealed class NoOpSender : ISender
    {
        public Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default)
            => Task.FromResult(default(TResponse)!);
        public Task Send<TRequest>(TRequest request, CancellationToken cancellationToken = default) where TRequest : IRequest
            => Task.CompletedTask;
        public Task<object?> Send(object request, CancellationToken cancellationToken = default)
            => Task.FromResult<object?>(null);
        public IAsyncEnumerable<TResponse> CreateStream<TResponse>(IStreamRequest<TResponse> request, CancellationToken cancellationToken = default)
            => EmptyAsync<TResponse>();
        public IAsyncEnumerable<object?> CreateStream(object request, CancellationToken cancellationToken = default)
            => EmptyAsync<object?>();

        private static async IAsyncEnumerable<T> EmptyAsync<T>()
        {
            await Task.CompletedTask;
            yield break;
        }
    }

    private sealed class NoOpTriggerService : IHighRiskActivityTriggerService
    {
        public Task NotifyIfHighRiskAsync(HighRiskActivityEventNotification notification, CancellationToken ct = default)
            => Task.CompletedTask;
    }
}
