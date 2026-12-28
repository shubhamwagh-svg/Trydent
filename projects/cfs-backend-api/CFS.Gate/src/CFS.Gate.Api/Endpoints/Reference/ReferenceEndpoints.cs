using CFS.Gate.Application.Reference.Query;
using FastEndpoints;
using MediatR;

namespace CFS.Gate.Api.Endpoints.Reference;

public sealed class GetMovementTypesEndpoint(ISender sender) : EndpointWithoutRequest<IReadOnlyList<string>>
{
    public override void Configure()
    {
        Get("gate/reference/movement-types");
        AuthSchemes("Bearer");
        Policies("gate-events.view|gate.events.read");
        Tags("Gate Reference");
        Summary(s =>
        {
            s.Summary = "Get valid Gate Movement Types";
            s.Description = "Returns the standard list of movement types (DROP IMPORT, DROP EXPORT, PICKUP IMPORT, etc.) for UI dropdowns.";
        });
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var result = await sender.Send(new GetMovementTypesQuery(), ct);
        await Send.OkAsync(result, ct);
    }
}

public sealed class GetContainerTypesEndpoint(ISender sender) : EndpointWithoutRequest<IReadOnlyList<string>>
{
    public override void Configure()
    {
        Get("gate/reference/container-types");
        AuthSchemes("Bearer");
        Policies("gate-events.view|gate.events.read");
        Tags("Gate Reference");
        Summary(s =>
        {
            s.Summary = "Get valid Container Types";
            s.Description = "Returns the standard list of container types (DC, HC, RF, OT, etc.) for UI dropdowns.";
        });
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var result = await sender.Send(new GetContainerTypesQuery(), ct);
        await Send.OkAsync(result, ct);
    }
}

