using CFS.YardOps.Api.Endpoints.Reference;
using CFS.YardOps.Api.Swagger;
using CFS.YardOps.Application;
using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.YardEvents;
using FastEndpoints;
using FastEndpoints.Swagger;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using NSwag;
using NSwag.Generation;
using Xunit;

namespace CFS.YardOps.Test;

public sealed class EquipmentSwaggerTests
{
    [Fact]
    public async Task SwaggerDocument_IncludesAllEquipmentEndpoints_UnderEquipmentTag()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddApplication();
        builder.Services.AddSingleton<IYardOpsDbContext>(_ => new TaskBulkAndYardMapApiTests.FakeYardOpsDbContext());
        builder.Services.AddSingleton<IRequestContextAccessor, StubContextAccessor>();
        builder.Services.AddSingleton<IImageStorage, StubImageStorage>();
        builder.Services
            .AddFastEndpoints(o => o.Assemblies = [typeof(CreateEquipmentEndpoint).Assembly])
            .SwaggerDocument(o =>
            {
                o.EnableJWTBearerAuth = true;
                o.ExcludeNonFastEndpoints = true;
                o.AutoTagPathSegmentIndex = 0;
                o.DocumentSettings = s =>
                {
                    s.DocumentName = "v1";
                    s.Title = "CFS YardOps & Task API";
                    s.Version = "v1";
                    s.DocumentProcessors.Add(new SignalRDocumentProcessor());
                };
            });

        builder.Services.AddAuthentication();
        builder.Services.AddAuthorization();

        await using var app = builder.Build();
        app.UseSwaggerGen();
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseFastEndpoints(c =>
        {
            c.Endpoints.Configurator = Program.ConfigureEndpointSwaggerTags;
        });

        await app.StartAsync();
        try
        {
            var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
            using var http = new HttpClient { BaseAddress = new Uri(address) };
            var json = await http.GetStringAsync("/swagger/v1/swagger.json");
            var doc = await OpenApiDocument.FromJsonAsync(json);
            var allPaths = string.Join(", ", doc.Paths.Keys.OrderBy(x => x));

        Assert.True(doc.Paths.TryGetValue("/api/equipment", out var equipmentPath), $"Expected /api/equipment in Swagger. Actual paths ({doc.Paths.Count}): [{allPaths}]");
        Assert.True(equipmentPath.ContainsKey("get"), "Expected GET /api/equipment in Swagger.");
        Assert.True(equipmentPath.ContainsKey("post"), "Expected POST /api/equipment in Swagger.");
        Assert.Contains("Equipment", equipmentPath["get"].Tags);
        Assert.Contains("Equipment", equipmentPath["post"].Tags);
        Assert.DoesNotContain("Task", equipmentPath["post"].Tags);

        Assert.True(doc.Paths.TryGetValue("/api/equipment/{equipmentId}", out var equipmentByIdPath));
        Assert.True(equipmentByIdPath.ContainsKey("put"));
        Assert.True(equipmentByIdPath.ContainsKey("delete"));
        Assert.Contains("Equipment", equipmentByIdPath["put"].Tags);
        Assert.Contains("Equipment", equipmentByIdPath["delete"].Tags);
        Assert.DoesNotContain("Task", equipmentByIdPath["put"].Tags);

        Assert.True(doc.Paths.TryGetValue("/api/equipment/{equipmentId}/sensors", out var sensorsPath));
        Assert.True(sensorsPath.ContainsKey("get"));
        Assert.True(sensorsPath.ContainsKey("put"));
        Assert.Contains("Equipment", sensorsPath["get"].Tags);
        Assert.Contains("Equipment", sensorsPath["put"].Tags);
        Assert.DoesNotContain("Task", sensorsPath["put"].Tags);

        Assert.True(doc.Paths.TryGetValue("/api/equipment/devices/events", out var eventsPath));
        Assert.True(eventsPath.ContainsKey("post"));
        Assert.True(eventsPath.ContainsKey("get"));
        Assert.Contains("Equipment", eventsPath["post"].Tags);
        Assert.Contains("Equipment", eventsPath["get"].Tags);

        Assert.True(doc.Paths.TryGetValue("/api/equipment/devices/events/history", out var historyPath));
        Assert.True(historyPath.ContainsKey("get"));
        Assert.Contains("Equipment", historyPath["get"].Tags);

        // Verify existing non-equipment groups retain their exact tags
        Assert.True(doc.Paths.TryGetValue("/api/tasks", out var tasksPath));
        Assert.Contains("Task", tasksPath["get"].Tags);
        Assert.True(doc.Paths.TryGetValue("/api/rules", out var rulesPath));
        Assert.Contains("Rules", rulesPath["get"].Tags);
            Assert.True(doc.Paths.TryGetValue("/api/yard-events", out var yardEventsPath));
            Assert.Contains("YardOps", yardEventsPath["get"].Tags);
        }
        finally
        {
            await app.StopAsync();
        }
    }

    private sealed class StubContextAccessor : IRequestContextAccessor
    {
        public RequestContext GetRequiredContext() => new(Guid.Empty, Guid.Empty, Guid.Empty);
    }

    private sealed class StubImageStorage : IImageStorage
    {
        public Task<StoredImage> UploadAsync(ImageUpload request, CancellationToken ct) =>
            Task.FromResult(new StoredImage("k", "https://local/k", "image/jpeg", 1));
        public Task DeleteAsync(string key, CancellationToken ct) => Task.CompletedTask;
    }
}
