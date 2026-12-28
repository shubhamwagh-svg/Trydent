using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Tasks.DTOs;
using CFS.YardOps.Application.Tasks.Services;
using FastEndpoints;

namespace CFS.YardOps.Api.Endpoints.Settings;

public sealed class GetSettingsEndpoint(ITaskService service, IRequestContextAccessor ctx) : EndpointWithoutRequest<RehandleSettingsDto>
{
    public override void Configure()
    {
        Get("api/tasks/settings");
        Policies("tasks.view");
        Tags("Settings");
        Summary(s =>
        {
            s.Summary = "Get rehandle strategy settings for site";
            s.Description = "Returns current settings including mode, temporary staging area, and 7-factor optimization weights.";
        });
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await service.GetSettingsAsync(c.ClientId, c.SiteId, ct);
        await Send.OkAsync(result, ct);
    }
}

public sealed class UpdateSettingsEndpoint(ITaskService service, IRequestContextAccessor ctx) : Endpoint<RehandleSettingsDto, RehandleSettingsDto>
{
    public override void Configure()
    {
        Put("api/tasks/settings");
        Policies("tasks.manage");
        Tags("Settings");
        Summary(s =>
        {
            s.Summary = "Replace rehandle strategy settings for site";
            s.Description = "Updates mode, staging area, and weights (which must total exactly 100).";
        });
    }

    public override async Task HandleAsync(RehandleSettingsDto r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await service.UpdateSettingsAsync(c.ClientId, c.SiteId, r, c.UserId.ToString(), ct);
        await Send.OkAsync(result, ct);
    }
}

