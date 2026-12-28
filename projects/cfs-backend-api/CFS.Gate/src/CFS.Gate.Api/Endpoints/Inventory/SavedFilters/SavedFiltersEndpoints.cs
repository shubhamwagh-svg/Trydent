using System.Text.Json;
using CFS.Gate.Api.Endpoints.Common;
using CFS.Gate.Application.Inventory.Commands;
using CFS.Gate.Application.Inventory.Models;
using CFS.Gate.Application.Inventory.Queries;
using FastEndpoints;
using MediatR;

namespace CFS.Gate.Api.Endpoints.Inventory.SavedFilters;

public sealed class GetSavedFiltersRequest : TenantScopedRequest
{
}

public sealed class GetSavedFiltersEndpoint(ISender sender) : Endpoint<GetSavedFiltersRequest, IReadOnlyList<SavedFilterDto>>
{
    public override void Configure()
    {
        Get("inventory/saved-filters");
        AuthSchemes("Bearer");
        Policies("yard-inventory.view|inventory.read");
        Tags("Inventory");
        Summary(s =>
        {
            s.Summary = "List user saved filter sets";
            s.Description = "Returns the authenticated user's saved filter configurations for quick retrieval.";
        });
    }

    public override async Task HandleAsync(GetSavedFiltersRequest request, CancellationToken ct)
    {
        var result = await sender.Send(new GetSavedFiltersQuery(), ct);
        await Send.OkAsync(result, ct);
    }
}

public sealed class CreateSavedFilterRequest : TenantScopedRequest
{
    public string Name { get; set; } = null!;
    public bool IsDefault { get; set; }
    public string? Search { get; set; }
    public object? Quick { get; set; }
    public object? Advanced { get; set; }
}

public sealed class CreateSavedFilterEndpoint(ISender sender) : Endpoint<CreateSavedFilterRequest, SavedFilterDto>
{
    public override void Configure()
    {
        Post("inventory/saved-filters");
        AuthSchemes("Bearer");
        Policies("yard-inventory.view|inventory.read");
        Tags("Inventory");
        Summary(s =>
        {
            s.Summary = "Save a filter configuration";
            s.Description = "Creates a new named filter set for the current user containing search, quick filters, and advanced criteria.";
        });
    }

    public override async Task HandleAsync(CreateSavedFilterRequest request, CancellationToken ct)
    {
        var quickJson = request.Quick != null ? JsonSerializer.Serialize(request.Quick) : null;
        var advancedJson = request.Advanced != null ? JsonSerializer.Serialize(request.Advanced) : null;

        var cmd = new CreateSavedFilterCommand(new CreateSavedFilterRequestDto(
            request.Name,
            request.IsDefault,
            request.Search,
            quickJson,
            advancedJson));

        var result = await sender.Send(cmd, ct);
        await Send.CreatedAtAsync<GetSavedFiltersEndpoint>(null, result, cancellation: ct);
    }
}

public sealed class DeleteSavedFilterRequest : TenantScopedRequest
{
    public Guid Id { get; set; }
}

public sealed class DeleteSavedFilterEndpoint(ISender sender) : Endpoint<DeleteSavedFilterRequest>
{
    public override void Configure()
    {
        Delete("inventory/saved-filters/{id}");
        AuthSchemes("Bearer");
        Policies("yard-inventory.view|inventory.read");
        Tags("Inventory");
        Summary(s =>
        {
            s.Summary = "Delete a saved filter set";
            s.Description = "Removes a saved filter preset belonging to the user.";
        });
    }

    public override async Task HandleAsync(DeleteSavedFilterRequest request, CancellationToken ct)
    {
        await sender.Send(new DeleteSavedFilterCommand(request.Id), ct);
        await Send.NoContentAsync(ct);
    }
}
