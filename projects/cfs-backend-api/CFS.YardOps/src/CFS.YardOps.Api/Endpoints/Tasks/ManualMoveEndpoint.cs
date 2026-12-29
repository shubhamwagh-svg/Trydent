using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Tasks.DTOs;
using CFS.YardOps.Application.Tasks.Services;
using FastEndpoints;

namespace CFS.YardOps.Api.Endpoints.Tasks;

public sealed class ManualMoveHttpRequest
{
    public string ContainerNo { get; set; } = string.Empty;
    public string? From { get; set; }
    public string? To { get; set; }
    public string? Destination { get; set; }
    public string? Reason { get; set; }
    public string? Notes { get; set; }
    public string? EquipmentId { get; set; }
    public string? Equipment { get; set; }
    public string? OperatorId { get; set; }
    public string? Operator { get; set; }
}

public sealed class ManualMoveEndpoint(ITaskService service, IRequestContextAccessor ctx)
    : Endpoint<ManualMoveHttpRequest, ManualMoveResponse>
{
    public override void Configure()
    {
        Post("api/yard/manual-moves");
        Policies("tasks.manage|yard-maps.manage");
        Tags("Yard");
        Summary(s =>
        {
            s.Summary = "Perform a manual container move";
            s.Description = "Creates a completed REHANDLE task, moves the container placement to the target slot, records a manual yard event, and invalidates yard occupancy cache.";
        });
    }

    public override async Task HandleAsync(ManualMoveHttpRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var toSlot = !string.IsNullOrWhiteSpace(r.To) ? r.To : (r.Destination ?? string.Empty);
        var equipment = !string.IsNullOrWhiteSpace(r.EquipmentId) ? r.EquipmentId : r.Equipment;

        var result = await service.CreateManualMoveAsync(
            c.ClientId,
            c.SiteId,
            c.UserId.ToString("D"),
            c.UserName,
            new CreateManualMoveRequest(
                ContainerNo: r.ContainerNo,
                From: r.From,
                To: toSlot,
                Reason: r.Reason,
                Notes: r.Notes,
                EquipmentId: equipment,
                OperatorId: r.OperatorId,
                Operator: r.Operator),
            ct);

        await Send.OkAsync(result, ct);
    }
}
