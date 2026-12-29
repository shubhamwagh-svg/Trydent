using CFS.Admin.Api;
using CFS.Admin.Domain;
using CFS.Admin.Application.Clients;
using FastEndpoints;
using Mapster;
using MediatR;

namespace CFS.Admin.Api.Endpoints.Clients;

public sealed class GetClientsEndpoint(ISender sender) : Endpoint<GetClientsPagedRequest>
{
    public override void Configure()
    {
        Get("/api/clients");
        Roles(EndpointAccess.ClientsRead);
        Description(x => x.WithTags(ApiTags.Clients));
        Summary(s =>
        {
            s.Summary = "List clients";
            s.Description = "Returns clients either as an unpaged list or a paginated, filtered, and sorted result set when query parameters are supplied.";
        });
    }

    public override async Task HandleAsync(GetClientsPagedRequest req, CancellationToken ct)
    {
        if (req.Page.HasValue || req.PageSize.HasValue || !string.IsNullOrWhiteSpace(req.Search) ||
            !string.IsNullOrWhiteSpace(req.Status) || !string.IsNullOrWhiteSpace(req.PlanId) ||
            req.From.HasValue || req.To.HasValue || !string.IsNullOrWhiteSpace(req.Sort))
        {
            var filter = new ClientQueryFilter(
                Page: req.Page ?? 1,
                PageSize: req.PageSize ?? 20,
                Search: req.Search,
                Status: req.Status,
                PlanId: req.PlanId,
                From: req.From,
                To: req.To,
                Sort: req.Sort
            );
            await HttpContext.ExecuteResultAsync(await sender.Send(new GetClientsPagedQuery(filter), ct));
            return;
        }

        await HttpContext.ExecuteResultAsync(await sender.Send(new GetClientsQuery(), ct));
    }
}
