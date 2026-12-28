using CFS.Admin.Api;
using CFS.Admin.Application.Clients;
using CFS.Admin.Domain;
using FastEndpoints;
using MediatR;

namespace CFS.Admin.Api.Endpoints.Clients;

public sealed class GetClientsPagedRequest
{
    public int? Page { get; set; }
    public int? PageSize { get; set; }
    public string? Sort { get; set; }
    public string? Search { get; set; }
    public string? Status { get; set; }
    public string? PlanId { get; set; }
    public DateTimeOffset? From { get; set; }
    public DateTimeOffset? To { get; set; }
}

public sealed class ClientsSummaryRequest
{
    public DateTimeOffset? From { get; set; }
    public DateTimeOffset? To { get; set; }
}

public sealed class GetClientsSummaryEndpoint(ISender sender) : Endpoint<ClientsSummaryRequest>
{
    public override void Configure()
    {
        Get("/api/clients/summary");
        Roles(EndpointAccess.ClientsRead);
        Description(x => x.WithTags(ApiTags.Clients));
        Summary(s =>
        {
            s.Summary = "Get clients summary metrics";
            s.Description = "Returns aggregate client statistics optionally filtered by creation date range.";
        });
    }

    public override async Task HandleAsync(ClientsSummaryRequest req, CancellationToken ct)
        => await HttpContext.ExecuteResultAsync(await sender.Send(new GetClientsSummaryQuery(req.From, req.To), ct));
}

public sealed class GetClientDetailRequest
{
    public Guid Id { get; set; }
}

public sealed class GetClientDetailEndpoint(ISender sender) : Endpoint<GetClientDetailRequest>
{
    public override void Configure()
    {
        Get("/api/clients/{id:guid}");
        Roles(EndpointAccess.ClientsRead);
        Description(x => x.WithTags(ApiTags.Clients));
        Summary(s =>
        {
            s.Summary = "Get client details";
            s.Description = "Returns detailed information for a specific client by its unique identifier.";
        });
    }

    public override async Task HandleAsync(GetClientDetailRequest req, CancellationToken ct)
        => await HttpContext.ExecuteResultAsync(await sender.Send(new GetClientDetailQuery(req.Id), ct));
}

public sealed class GetClientSitesEndpoint(ISender sender) : Endpoint<GetClientDetailRequest>
{
    public override void Configure()
    {
        Get("/api/clients/{id:guid}/sites");
        Roles(EndpointAccess.ClientsRead);
        Description(x => x.WithTags(ApiTags.Clients));
        Summary(s =>
        {
            s.Summary = "List sites for a client";
            s.Description = "Returns all sites belonging to the specified client.";
        });
    }

    public override async Task HandleAsync(GetClientDetailRequest req, CancellationToken ct)
        => await HttpContext.ExecuteResultAsync(await sender.Send(new GetClientSitesQuery(req.Id), ct));
}

public sealed class UploadClientLogoRequest
{
    public Guid Id { get; set; }
    public IFormFile? File { get; set; }
    public string? LogoKey { get; set; }
}

public sealed class UploadClientLogoEndpoint(ISender sender) : Endpoint<UploadClientLogoRequest>
{
    public override void Configure()
    {
        Post("/api/clients/{id:guid}/logo");
        Roles(EndpointAccess.ClientsManage);
        AllowFileUploads();
        Description(x => x.WithTags(ApiTags.Clients));
        Summary(s =>
        {
            s.Summary = "Upload or update client logo";
            s.Description = "Updates the logo key or validates and registers an uploaded PNG, JPG, or WebP logo (up to 2 MB) for the specified client.";
        });
    }

    public override async Task HandleAsync(UploadClientLogoRequest req, CancellationToken ct)
    {
        string? logoKey = req.LogoKey;

        if (req.File is not null && req.File.Length > 0)
        {
            if (req.File.Length > 2 * 1024 * 1024)
            {
                HttpContext.Response.StatusCode = StatusCodes.Status400BadRequest;
                await HttpContext.Response.WriteAsJsonAsync(new { error = "File size exceeds 2 MB limit." }, ct);
                return;
            }

            var ext = Path.GetExtension(req.File.FileName).ToLowerInvariant();
            if (ext is not (".png" or ".jpg" or ".jpeg" or ".webp"))
            {
                HttpContext.Response.StatusCode = StatusCodes.Status400BadRequest;
                await HttpContext.Response.WriteAsJsonAsync(new { error = "Only PNG, JPG, and WebP images are allowed." }, ct);
                return;
            }

            logoKey = $"clients/{req.Id}/logo{ext}";
        }

        if (string.IsNullOrWhiteSpace(logoKey))
        {
            logoKey = $"clients/{req.Id}/logo.png";
        }

        var result = await sender.Send(new UpdateClientLogoCommand(req.Id, logoKey), ct);
        if (result.IsSuccess)
        {
            HttpContext.Response.StatusCode = StatusCodes.Status200OK;
            await HttpContext.Response.WriteAsJsonAsync(new { logoKey = result.Value, logoUrl = $"/api/clients/{req.Id}/logo" }, ct);
            return;
        }

        await HttpContext.ExecuteResultAsync(result);
    }
}

public sealed class DeleteClientLogoEndpoint(ISender sender) : Endpoint<GetClientDetailRequest>
{
    public override void Configure()
    {
        Delete("/api/clients/{id:guid}/logo");
        Roles(EndpointAccess.ClientsManage);
        Description(x => x.WithTags(ApiTags.Clients));
        Summary(s =>
        {
            s.Summary = "Remove client logo";
            s.Description = "Clears the stored logo reference for the specified client.";
        });
    }

    public override async Task HandleAsync(GetClientDetailRequest req, CancellationToken ct)
    {
        var result = await sender.Send(new UpdateClientLogoCommand(req.Id, null), ct);
        if (result.IsSuccess)
        {
            HttpContext.Response.StatusCode = StatusCodes.Status204NoContent;
            return;
        }

        await HttpContext.ExecuteResultAsync(result);
    }
}

public sealed class UpdateClientStatusRequest
{
    public Guid Id { get; set; }
    public string Status { get; set; } = "Active";
}

public sealed class UpdateClientStatusEndpoint(ISender sender) : Endpoint<UpdateClientStatusRequest>
{
    public override void Configure()
    {
        Patch("/api/clients/{id:guid}/status");
        Roles(EndpointAccess.ClientsManage);
        Description(x => x.WithTags(ApiTags.Clients));
        Summary(s =>
        {
            s.Summary = "Update client status";
            s.Description = "Changes the lifecycle status (e.g., Active, Inactive, Suspended) of the specified client.";
        });
    }

    public override async Task HandleAsync(UpdateClientStatusRequest req, CancellationToken ct)
    {
        var result = await sender.Send(new UpdateClientStatusCommand(req.Id, req.Status), ct);
        if (result.IsSuccess)
        {
            HttpContext.Response.StatusCode = StatusCodes.Status204NoContent;
            return;
        }

        await HttpContext.ExecuteResultAsync(result);
    }
}
