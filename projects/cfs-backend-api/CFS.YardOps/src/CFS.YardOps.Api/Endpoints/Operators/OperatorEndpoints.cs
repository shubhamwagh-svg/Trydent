using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Tasks.DTOs;
using CFS.YardOps.Application.Tasks.Services;
using FastEndpoints;

namespace CFS.YardOps.Api.Endpoints.Operators;

public sealed class GetMyOperatorProfileEndpoint(IOperatorOperationsService service, IRequestContextAccessor ctx)
    : EndpointWithoutRequest<OperatorProfileDto>
{
    public override void Configure()
    {
        Get("api/operators/me");
        Policies("tasks.view|tasks.manage");
        Tags("Operators");
        Summary(s =>
        {
            s.Summary = "Get current logged-in operator profile";
            s.Description = "Returns badge, assigned equipment, zone, and shift window for the logged-in operator.";
        });
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await service.GetMyProfileAsync(c.ClientId, c.SiteId, c.UserId, c.UserName, ct);
        await Send.OkAsync(result, ct);
    }
}

public sealed class GetMyShiftRequest
{
    public string? Date { get; set; }
}

public sealed class GetMyShiftEndpoint(IOperatorOperationsService service, IRequestContextAccessor ctx)
    : Endpoint<GetMyShiftRequest, OperatorShiftDto>
{
    public override void Configure()
    {
        Get("api/operators/me/shift");
        Policies("tasks.view|tasks.manage");
        Tags("Operators");
        Summary(s =>
        {
            s.Summary = "Get current operator shift and breaks";
            s.Description = "Returns shift start/end timestamps and breaks for the specified yyyy-MM-dd date (defaults to today).";
        });
    }

    public override async Task HandleAsync(GetMyShiftRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await service.GetShiftAsync(c.ClientId, c.SiteId, c.UserId, c.UserName, r.Date, ct);
        await Send.OkAsync(result, ct);
    }
}

public sealed class StartMyShiftEndpoint(IOperatorOperationsService service, IRequestContextAccessor ctx)
    : EndpointWithoutRequest<OperatorShiftDto>
{
    public override void Configure()
    {
        Post("api/operators/me/shift/start");
        Policies("tasks.view|tasks.manage");
        Tags("Operators");
        Summary(s =>
        {
            s.Summary = "Start current operator shift";
        });
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await service.StartShiftAsync(c.ClientId, c.SiteId, c.UserId, c.UserName, ct);
        await Send.OkAsync(result, ct);
    }
}

public sealed class EndMyShiftEndpoint(IOperatorOperationsService service, IRequestContextAccessor ctx)
    : EndpointWithoutRequest<OperatorShiftDto>
{
    public override void Configure()
    {
        Post("api/operators/me/shift/end");
        Policies("tasks.view|tasks.manage");
        Tags("Operators");
        Summary(s =>
        {
            s.Summary = "End current operator shift";
        });
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await service.EndShiftAsync(c.ClientId, c.SiteId, c.UserId, c.UserName, ct);
        await Send.OkAsync(result, ct);
    }
}

public sealed class StartMyBreakEndpoint(IOperatorOperationsService service, IRequestContextAccessor ctx)
    : EndpointWithoutRequest<OperatorShiftDto>
{
    public override void Configure()
    {
        Post("api/operators/me/break/start");
        Policies("tasks.view|tasks.manage");
        Tags("Operators");
        Summary(s =>
        {
            s.Summary = "Start a break during the current shift";
        });
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await service.StartBreakAsync(c.ClientId, c.SiteId, c.UserId, c.UserName, ct);
        await Send.OkAsync(result, ct);
    }
}

public sealed class EndMyBreakEndpoint(IOperatorOperationsService service, IRequestContextAccessor ctx)
    : EndpointWithoutRequest<OperatorShiftDto>
{
    public override void Configure()
    {
        Post("api/operators/me/break/end");
        Policies("tasks.view|tasks.manage");
        Tags("Operators");
        Summary(s =>
        {
            s.Summary = "End the active break during the current shift";
        });
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await service.EndBreakAsync(c.ClientId, c.SiteId, c.UserId, c.UserName, ct);
        await Send.OkAsync(result, ct);
    }
}

public sealed class GetMyMovesRequest
{
    public string? Date { get; set; }
}

public sealed class GetMyMovesEndpoint(IOperatorOperationsService service, IRequestContextAccessor ctx)
    : Endpoint<GetMyMovesRequest, IReadOnlyList<OperatorMoveDto>>
{
    public override void Configure()
    {
        Get("api/operators/me/moves");
        Policies("tasks.view|tasks.manage");
        Tags("Operators");
        Summary(s =>
        {
            s.Summary = "Get scan and manual move history for the logged-in operator";
        });
    }

    public override async Task HandleAsync(GetMyMovesRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await service.GetMyMovesAsync(c.ClientId, c.SiteId, c.UserId, c.UserName, r.Date, ct);
        await Send.OkAsync(result, ct);
    }
}

public sealed class GetOperatorSessionsEndpoint(IOperatorOperationsService service, IRequestContextAccessor ctx)
    : EndpointWithoutRequest<IReadOnlyList<OperatorSessionDto>>
{
    public override void Configure()
    {
        Get("api/operators/sessions");
        Policies("tasks.view|tasks.manage");
        Tags("Operators");
        Summary(s =>
        {
            s.Summary = "Get active operator sessions for the site";
        });
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await service.GetSessionsAsync(c.ClientId, c.SiteId, ct);
        await Send.OkAsync(result, ct);
    }
}

public sealed class GetMyTaskCountsRequest
{
    public string? View { get; set; }
    public bool? Mine { get; set; }
}

public sealed class GetMyTaskCountsEndpoint(IOperatorOperationsService service, IRequestContextAccessor ctx)
    : Endpoint<GetMyTaskCountsRequest, OperatorTaskCountsDto>
{
    public override void Configure()
    {
        Get("api/operators/me/task-counts");
        Policies("tasks.view|tasks.manage");
        Tags("Operators");
        Summary(s =>
        {
            s.Summary = "Get operator home KPI task counts in one call";
            s.Description = "Returns all, assigned, unassigned, completed, review, and open operator alert counts with cascading chains counted as 1 task.";
        });
    }

    public override async Task HandleAsync(GetMyTaskCountsRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await service.GetMyTaskCountsAsync(
            c.ClientId,
            c.SiteId,
            c.UserId,
            c.UserName,
            r.View,
            r.Mine,
            ct,
            c.UserAliases);
        await Send.OkAsync(result, ct);
    }
}
