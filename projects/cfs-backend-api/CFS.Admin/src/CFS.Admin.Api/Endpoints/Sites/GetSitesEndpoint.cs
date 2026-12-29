using CFS.Admin.Api;
using CFS.Admin.Domain;
using CFS.Admin.Application.Sites;
using FastEndpoints;
using MediatR;

namespace CFS.Admin.Api.Endpoints.Sites;

public sealed class GetSitesEndpoint(ISender sender) : Endpoint<GetSitesRequest>
{
    public override void Configure()
    {
        Get("/api/sites");
        Roles(EndpointAccess.SitesRead);
        Description(x => x.WithTags(ApiTags.Sites));
        Summary(s =>
        {
            s.Summary = "List sites";
            s.Description = "Returns sites accessible to the caller as either a plain list or a paginated, filtered, and sorted result set.";
        });
    }

    public override async Task HandleAsync(GetSitesRequest req, CancellationToken ct)
    {
        if (req.Page.HasValue || req.PageSize.HasValue || !string.IsNullOrWhiteSpace(req.Search) ||
            !string.IsNullOrWhiteSpace(req.Status) || !string.IsNullOrWhiteSpace(req.Region) ||
            !string.IsNullOrWhiteSpace(req.Country) || req.From.HasValue || req.To.HasValue ||
            !string.IsNullOrWhiteSpace(req.Sort))
        {
            var filter = new SiteQueryFilter(
                Page: req.Page ?? 1,
                PageSize: req.PageSize ?? 10,
                Sort: req.Sort,
                Search: req.Search,
                Status: req.Status,
                Region: req.Region,
                Country: req.Country,
                ClientId: req.ClientId,
                From: req.From,
                To: req.To
            );
            await HttpContext.ExecuteResultAsync(await sender.Send(new GetSitesPagedQuery(filter), ct));
            return;
        }

        await HttpContext.ExecuteResultAsync(await sender.Send(new GetSitesQuery(req.ClientId), ct));
    }
}
