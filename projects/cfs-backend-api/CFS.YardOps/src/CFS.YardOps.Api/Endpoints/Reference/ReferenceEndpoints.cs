using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Tasks.DTOs;
using CFS.YardOps.Application.Tasks.Services;
using FastEndpoints;

namespace CFS.YardOps.Api.Endpoints.Reference;

public sealed class GetEquipmentRequest
{
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 25;
    public string? Type { get; set; }
    public string? Status { get; set; }
}

public sealed class GetEquipmentEndpoint(ITaskService service, IRequestContextAccessor ctx) : Endpoint<GetEquipmentRequest, EquipmentPagedResponse>
{
    public override void Configure()
    {
        Get("api/equipment");
        Policies("equipment-inspection.view|tasks.view");
        Tags("Equipment");
        Summary(s =>
        {
            s.Summary = "List registered equipment";
            s.Description = "Returns registered equipment units filterable by type and status.";
        });
    }

    public override async Task HandleAsync(GetEquipmentRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await service.GetEquipmentAsync(c.ClientId, c.SiteId, r.Page, r.PageSize, r.Type, r.Status, ct);
        await Send.OkAsync(result, ct);
    }
}

public sealed class CreateEquipmentEndpoint(ITaskService service, IRequestContextAccessor ctx) : Endpoint<EquipmentDto, EquipmentDto>
{
    public override void Configure()
    {
        Post("api/equipment");
        Policies("equipment-inspection.manage|tasks.manage");
        Tags("Equipment");
        Summary(s =>
        {
            s.Summary = "Register new equipment";
            s.Description = "Registers a new equipment unit in the equipment register.";
        });
    }

    public override async Task HandleAsync(EquipmentDto r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await service.CreateEquipmentAsync(c.ClientId, c.SiteId, r, c.UserId.ToString(), ct);
        await Send.OkAsync(result, ct);
    }
}

public sealed class UpdateEquipmentRequest
{
    public string EquipmentId { get; set; } = string.Empty;
    public string Type { get; set; } = string.Empty;
    public string MakeModel { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public string? SerialNumber { get; set; }
    public string? AssignedOperator { get; set; }
    public string? CurrentLocation { get; set; }
    public bool? IsActive { get; set; }
    public string? EdgeDeviceId { get; set; }
    public int? HeartbeatTimeoutSeconds { get; set; }
}

public sealed class UpdateEquipmentEndpoint(ITaskService service, IRequestContextAccessor ctx) : Endpoint<UpdateEquipmentRequest, EquipmentDto>
{
    public override void Configure()
    {
        Put("api/equipment/{equipmentId}");
        Policies("equipment-inspection.manage|tasks.manage");
        Tags("Equipment");
        Summary(s =>
        {
            s.Summary = "Edit equipment details";
            s.Description = "Updates type, make/model, status, and assigned operator.";
        });
    }

    public override async Task HandleAsync(UpdateEquipmentRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var dto = new EquipmentDto(
            r.EquipmentId,
            r.Type,
            r.MakeModel,
            r.Status,
            r.SerialNumber,
            r.AssignedOperator,
            r.CurrentLocation,
            r.IsActive,
            r.EdgeDeviceId,
            HeartbeatTimeoutSeconds: r.HeartbeatTimeoutSeconds);
        var result = await service.UpdateEquipmentAsync(c.ClientId, c.SiteId, r.EquipmentId, dto, c.UserId.ToString(), ct);
        await Send.OkAsync(result, ct);
    }
}

public sealed class DeleteEquipmentRequest
{
    public string EquipmentId { get; set; } = string.Empty;
}

public sealed class DeleteEquipmentEndpoint(ITaskService service, IRequestContextAccessor ctx) : Endpoint<DeleteEquipmentRequest>
{
    public override void Configure()
    {
        Delete("api/equipment/{equipmentId}");
        Policies("equipment-inspection.manage|tasks.manage");
        Tags("Equipment");
        Summary(s =>
        {
            s.Summary = "Remove equipment";
            s.Description = "Removes equipment; refuses (HTTP 409) if currently assigned to an open task.";
        });
    }

    public override async Task HandleAsync(DeleteEquipmentRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        await service.DeleteEquipmentAsync(c.ClientId, c.SiteId, r.EquipmentId, c.UserId.ToString(), ct);
        await Send.NoContentAsync(ct);
    }
}

public sealed class GetOperatorsEndpoint(ITaskService service, IRequestContextAccessor ctx) : EndpointWithoutRequest<IReadOnlyList<OperatorDto>>
{
    public override void Configure()
    {
        Get("api/operators");
        Policies("tasks.view|tasks.manage");
        Tags("Operators");
        Summary(s =>
        {
            s.Summary = "Get users with operator role";
            s.Description = "Returns operators for assignment dropdowns.";
        });
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await service.GetOperatorsAsync(c.ClientId, c.SiteId, ct);
        await Send.OkAsync(result, ct);
    }
}

public sealed class GetYardSlotsRequest
{
    public string? Block { get; set; }
    public bool? Available { get; set; }
}

public sealed class GetYardSlotsEndpoint(ITaskService service, IRequestContextAccessor ctx) : Endpoint<GetYardSlotsRequest, IReadOnlyList<YardSlotDto>>
{
    public override void Configure()
    {
        Get("api/yard/slots");
        Policies("yard-maps.view|tasks.view");
        Tags("Yard");
        Summary(s =>
        {
            s.Summary = "Get valid yard slots";
            s.Description = "Returns yard slots used by the override picker and validation.";
        });
    }

    public override async Task HandleAsync(GetYardSlotsRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await service.GetYardSlotsAsync(c.ClientId, c.SiteId, r.Block, r.Available, ct);
        await Send.OkAsync(result, ct);
    }
}

public sealed class GetYardTempAreasEndpoint(ITaskService service, IRequestContextAccessor ctx) : EndpointWithoutRequest<IReadOnlyList<TempAreaDto>>
{
    public override void Configure()
    {
        Get("api/yard/temp-areas");
        Policies("yard-maps.view|tasks.view");
        Tags("Yard");
        Summary(s =>
        {
            s.Summary = "Get temporary staging areas";
            s.Description = "Returns temporary staging areas (e.g. TMP-01).";
        });
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await service.GetTempAreasAsync(c.ClientId, c.SiteId, ct);
        await Send.OkAsync(result, ct);
    }
}

public sealed class GetSitesEndpoint(ITaskService service, IRequestContextAccessor ctx) : EndpointWithoutRequest<IReadOnlyList<SiteDto>>
{
    public override void Configure()
    {
        Get("api/sites");
        Policies("site.view|tasks.view|yard-maps.view");
        Tags("Sites");
        Summary(s =>
        {
            s.Summary = "Get active sites";
            s.Description = "Returns sites for the Site dropdown filter.";
        });
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await service.GetSitesAsync(c.ClientId, c.SiteId, ct);
        await Send.OkAsync(result, ct);
    }
}

