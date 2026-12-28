using CFS.YardOps.Application.Common;
using CFS.YardOps.Application.YardEvents;
using FastEndpoints;
using MediatR;

namespace CFS.YardOps.Api.Endpoints.YardEvents;

public sealed record GetContainerDropYardEventsRequest
{
    [QueryParam]
    public string? ContainerNumber { get; init; }
}

public sealed class GetContainerDropYardEventsEndpoint(ISender sender)
    : Endpoint<GetContainerDropYardEventsRequest, IReadOnlyList<YardEventResponse>>
{
    public override void Configure()
    {
        Get("api/yard-events/container-drops");
        Policies("yard-inventory.view|spot-requests.manage");
        Tags("yard-events");
        Summary(s =>
        {
            s.Summary = "Get DROP yard events for a container after yard arrival";
            s.Description = "Returns all DROP yard events for the container after its latest Gate-In arrival in the yard. If no arrival record is found, returns the last 5 DROP yard events for that container. Excludes UNKNOWN container names.";
        });
    }

    public override async Task HandleAsync(GetContainerDropYardEventsRequest r, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(r.ContainerNumber))
        {
            throw new BadRequestException("ContainerNumber is required.");
        }

        var result = await sender.Send(
            new GetContainerDropYardEventsQuery(r.ContainerNumber),
            ct);

        var response = result
            .Select(YardEventResponse.FromDto)
            .ToList();

        await Send.OkAsync(response, ct);
    }
}
