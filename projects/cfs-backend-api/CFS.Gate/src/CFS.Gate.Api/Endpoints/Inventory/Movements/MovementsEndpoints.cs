using CFS.Gate.Api.Endpoints.Common;
using CFS.Gate.Application.Inventory.Commands;
using CFS.Gate.Application.Inventory.Models;
using CFS.Gate.Application.Inventory.Queries;
using FastEndpoints;
using MediatR;

namespace CFS.Gate.Api.Endpoints.Inventory.Movements;

public sealed class GetMovementsRequest : TenantScopedRequest
{
    public string ContainerNo { get; set; } = null!;
}

public sealed class GetMovementsEndpoint(ISender sender) : Endpoint<GetMovementsRequest, IReadOnlyList<ContainerMovementStageDto>>
{
    public override void Configure()
    {
        Get("inventory/containers/{containerNo}/movements");
        AuthSchemes("Bearer");
        Policies("yard-inventory.view|inventory.read");
        Tags("Inventory");
        Summary(s =>
        {
            s.Summary = "Container movement timeline";
            s.Description = "Returns the order-tracker timeline: Gate In, In Yard, Block Location, Movement(s), Gate Out in fixed stage order.";
        });
    }

    public override async Task HandleAsync(GetMovementsRequest request, CancellationToken ct)
    {
        var result = await sender.Send(new GetContainerMovementsQuery(request.ContainerNo), ct);
        await Send.OkAsync(result, ct);
    }
}

public sealed class MoveContainerRequest : TenantScopedRequest
{
    public string ContainerNo { get; set; } = null!;
    public string Block { get; set; } = null!;
    public string Row { get; set; } = null!;
    public string Bay { get; set; } = null!;
    public string Tier { get; set; } = null!;
    public string? Reason { get; set; }
}

public sealed class MoveContainerEndpoint(ISender sender) : Endpoint<MoveContainerRequest, ContainerMoveResultDto>
{
    public override void Configure()
    {
        Post("inventory/containers/{containerNo}/moves");
        AuthSchemes("Bearer");
        Policies("yard-inventory.manage|inventory.write");
        Tags("Inventory");
        Summary(s =>
        {
            s.Summary = "Place or move a container to a yard slot";
            s.Description = "Moves a container to a designated yard slot. Rejects with 409 if slot is occupied, container gated out, or active hold blocks move.";
        });
    }

    public override async Task HandleAsync(MoveContainerRequest request, CancellationToken ct)
    {
        var reqDto = new MoveContainerRequestDto(
            request.Block,
            request.Row,
            request.Bay,
            request.Tier,
            request.Reason);

        var result = await sender.Send(new MoveContainerCommand(request.ContainerNo, reqDto), ct);
        await Send.CreatedAtAsync<GetMovementsEndpoint>(new { containerNo = request.ContainerNo }, result, cancellation: ct);
    }
}
