using CFS.Admin.Api;
using CFS.Admin.Application.Users;
using CFS.Admin.Domain;
using FastEndpoints;
using MediatR;

namespace CFS.Admin.Api.Endpoints.Users;

public sealed class GetUsersEndpoint(ISender sender) : Endpoint<GetUsersRequest>
{
    public override void Configure()
    {
        Get("/api/users");
        Roles(EndpointAccess.Users);
        Description(x => x.WithTags(ApiTags.Users));
        Summary(s =>
        {
            s.Summary = "List users";
            s.Description = "Returns users filtered by client/site or as a paginated, searchable, and sortable list when paging or filter parameters are provided.";
        });
    }

    public override async Task HandleAsync(GetUsersRequest req, CancellationToken ct)
    {
        // Legacy compatibility: If only ClientId is provided and no pagination/search/status/date filter, return unpaged list
        if (req.ClientId.HasValue && !req.Page.HasValue && !req.PageSize.HasValue &&
            string.IsNullOrWhiteSpace(req.Search) && string.IsNullOrWhiteSpace(req.Status) &&
            !req.RoleId.HasValue && string.IsNullOrWhiteSpace(req.Role) &&
            !req.From.HasValue && !req.To.HasValue && string.IsNullOrWhiteSpace(req.Sort))
        {
            await HttpContext.ExecuteResultAsync(await sender.Send(new GetUsersQuery(req.ClientId.Value, req.SiteId), ct));
            return;
        }

        var filter = new UserQueryFilter(
            Page: req.Page ?? 1,
            PageSize: req.PageSize ?? 10,
            Sort: req.Sort,
            Search: req.Search,
            Status: req.Status,
            RoleId: req.RoleId,
            Role: req.Role,
            ClientId: req.ClientId,
            SiteId: req.SiteId,
            From: req.From,
            To: req.To
        );

        await HttpContext.ExecuteResultAsync(await sender.Send(new GetUsersPagedQuery(filter), ct));
    }
}
