using CFS.Gate.Api.Endpoints.Common;
using CFS.Gate.Application.Inventory.Commands;
using CFS.Gate.Application.Inventory.Models;
using CFS.Gate.Application.Inventory.Queries;
using FastEndpoints;
using MediatR;

namespace CFS.Gate.Api.Endpoints.Inventory.Customs;

public sealed class GetCustomsRequest : TenantScopedRequest
{
    public string ContainerNo { get; set; } = null!;
}

public sealed class GetCustomsEndpoint(ISender sender) : Endpoint<GetCustomsRequest, ContainerCustomsDto>
{
    public override void Configure()
    {
        Get("inventory/containers/{containerNo}/customs");
        AuthSchemes("Bearer");
        Policies("yard-inventory.view|inventory.read");
        Tags("Inventory");
        Summary(s =>
        {
            s.Summary = "Customs and CHA status";
            s.Description = "Returns stored Customs clearance status, CHA name, BOE number, examination date, and duty payment status (or null fields when none saved).";
        });
    }

    public override async Task HandleAsync(GetCustomsRequest request, CancellationToken ct)
    {
        var result = await sender.Send(new GetContainerCustomsQuery(request.ContainerNo), ct);
        await Send.OkAsync(result, ct);
    }
}

public sealed class UpsertCustomsRequest : TenantScopedRequest
{
    public string ContainerNo { get; set; } = null!;
    public string? CustomsStatus { get; set; }
    public string? Cha { get; set; }
    public string? BillOfEntry { get; set; }
    public DateTimeOffset? Examination { get; set; }
    public string? DutyPayment { get; set; }
}

public sealed class UpsertCustomsEndpoint(ISender sender) : Endpoint<UpsertCustomsRequest, ContainerCustomsDto>
{
    public override void Configure()
    {
        Put("inventory/containers/{containerNo}/customs");
        AuthSchemes("Bearer");
        Policies("yard-inventory.manage|inventory.write");
        Tags("Inventory");
        Summary(s =>
        {
            s.Summary = "Save or update Customs and CHA details";
            s.Description = "Creates or updates real Customs clearance status, CHA, Bill of Entry, examination date, and duty payment for a container.";
        });
    }

    public override async Task HandleAsync(UpsertCustomsRequest request, CancellationToken ct)
    {
        var dto = new UpsertCustomsRequestDto(
            request.CustomsStatus,
            request.Cha,
            request.BillOfEntry,
            request.Examination,
            request.DutyPayment);
        var result = await sender.Send(new UpsertContainerCustomsCommand(request.ContainerNo, dto), ct);
        await Send.OkAsync(result, ct);
    }
}
