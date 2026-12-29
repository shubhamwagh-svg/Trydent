using Ardalis.Result;
using CFS.Admin.Application.Abstractions;
using CFS.Admin.Application.Common;
using CFS.Admin.Domain;
using MediatR;

namespace CFS.Admin.Application.Sites;

public sealed record GetSitesPagedQuery(SiteQueryFilter Filter)
    : IRequest<Result<Common.PagedResult<SiteDetailDto>>>;

public sealed record GetSitesSummaryQuery(DateTimeOffset? From = null, DateTimeOffset? To = null, Guid? ClientId = null)
    : IRequest<Result<SiteSummaryCountsDto>>;

public sealed record GetSiteDetailQuery(Guid Id)
    : IRequest<Result<SiteDetailDto>>;

public sealed record GetSiteLocationsQuery(Guid SiteId)
    : IRequest<Result<IReadOnlyList<SiteLocationDto>>>;

public sealed record CreateSiteLocationCommand(Guid SiteId, string Name, string Code, string Type, string Status = "Active")
    : IRequest<Result<SiteLocationDto>>;

public sealed record UpdateSiteLocationCommand(Guid SiteId, Guid LocId, string Name, string Code, string Type, string Status)
    : IRequest<Result>;

public sealed record DeleteSiteLocationCommand(Guid SiteId, Guid LocId)
    : IRequest<Result>;

public sealed record UpdateSiteStatusCommand(Guid SiteId, string Status)
    : IRequest<Result>;

public sealed record GetSiteAssignedUsersQuery(Guid SiteId)
    : IRequest<Result<IReadOnlyList<SiteAssignedUserDto>>>;

public sealed record AssignUserToSiteCommand(Guid SiteId, Guid UserId, string Role)
    : IRequest<Result>;

public sealed record RemoveUserFromSiteCommand(Guid SiteId, Guid UserId)
    : IRequest<Result>;

public sealed class SiteHandlers(
    IAdminRepository repository,
    IUnitOfWork uow,
    ICurrentUser currentUser,
    IAuditService audit,
    ISender sender)
    : IRequestHandler<GetSitesPagedQuery, Result<Common.PagedResult<SiteDetailDto>>>,
      IRequestHandler<GetSitesSummaryQuery, Result<SiteSummaryCountsDto>>,
      IRequestHandler<GetSiteDetailQuery, Result<SiteDetailDto>>,
      IRequestHandler<GetSiteLocationsQuery, Result<IReadOnlyList<SiteLocationDto>>>,
      IRequestHandler<CreateSiteLocationCommand, Result<SiteLocationDto>>,
      IRequestHandler<UpdateSiteLocationCommand, Result>,
      IRequestHandler<DeleteSiteLocationCommand, Result>,
      IRequestHandler<UpdateSiteStatusCommand, Result>,
      IRequestHandler<GetSiteAssignedUsersQuery, Result<IReadOnlyList<SiteAssignedUserDto>>>,
      IRequestHandler<AssignUserToSiteCommand, Result>,
      IRequestHandler<RemoveUserFromSiteCommand, Result>
{
    public async Task<Result<Common.PagedResult<SiteDetailDto>>> Handle(GetSitesPagedQuery request, CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated) return Result<Common.PagedResult<SiteDetailDto>>.Unauthorized();
        var result = await repository.GetSitesPagedAsync(request.Filter, ct);
        return Result<Common.PagedResult<SiteDetailDto>>.Success(result);
    }

    public async Task<Result<SiteSummaryCountsDto>> Handle(GetSitesSummaryQuery request, CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated) return Result<SiteSummaryCountsDto>.Unauthorized();
        var result = await repository.GetSitesSummaryAsync(request.From, request.To, request.ClientId, ct);
        return Result<SiteSummaryCountsDto>.Success(result);
    }

    public async Task<Result<SiteDetailDto>> Handle(GetSiteDetailQuery request, CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated) return Result<SiteDetailDto>.Unauthorized();
        var site = await repository.GetSiteDetailAsync(request.Id, ct);
        if (site is null) return Result<SiteDetailDto>.NotFound();

        if (!AuthorizationRules.CanManageSite(currentUser, site.ClientId, site.Id) &&
            !currentUser.IsInRole(SystemRoles.SystemAdmin) &&
            !currentUser.IsInRole(SystemRoles.ClientAdmin))
        {
            return Result<SiteDetailDto>.Forbidden();
        }

        return Result<SiteDetailDto>.Success(site);
    }

    public async Task<Result<IReadOnlyList<SiteLocationDto>>> Handle(GetSiteLocationsQuery request, CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated) return Result<IReadOnlyList<SiteLocationDto>>.Unauthorized();
        var site = await repository.GetSiteAsync(request.SiteId, includeClient: true, tracking: false, ct: ct);
        if (site is null) return Result<IReadOnlyList<SiteLocationDto>>.NotFound();

        var locations = await repository.GetSiteLocationsAsync(request.SiteId, ct);
        return Result<IReadOnlyList<SiteLocationDto>>.Success(locations);
    }

    public async Task<Result<SiteLocationDto>> Handle(CreateSiteLocationCommand request, CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated) return Result<SiteLocationDto>.Unauthorized();
        var site = await repository.GetSiteAsync(request.SiteId, includeClient: true, tracking: true, ct: ct);
        if (site is null) return Result<SiteLocationDto>.NotFound();
        if (!AuthorizationRules.CanManageSite(currentUser, site.Client.Id, site.Id)) return Result<SiteLocationDto>.Forbidden();

        var code = request.Code.Trim().ToUpperInvariant();
        var existingLocations = await repository.GetSiteLocationsAsync(request.SiteId, ct);
        if (existingLocations.Any(l => l.Code.Equals(code, StringComparison.OrdinalIgnoreCase)))
        {
            return Result<SiteLocationDto>.Conflict("Location code already exists for this site.");
        }

        var location = new SiteLocation
        {
            SiteDatabaseId = site.DatabaseId,
            Site = site,
            Name = request.Name.Trim(),
            Code = code,
            Type = request.Type,
            Status = string.IsNullOrWhiteSpace(request.Status) ? "Active" : request.Status
        };

        repository.AddSiteLocation(location);
        await uow.SaveChangesAsync(ct);

        await audit.WriteAsync(new(
            currentUser.UserId,
            "SiteLocationCreated",
            "SiteLocation",
            location.Id.ToString(),
            site.Client.Id,
            site.Id,
            $"Created location '{location.Name}' ({location.Code})"), ct);

        return Result<SiteLocationDto>.Success(new SiteLocationDto(
            location.Id,
            site.Id,
            location.Name,
            location.Code,
            location.Type,
            location.Status,
            location.CreatedAt,
            location.UpdatedAt));
    }

    public async Task<Result> Handle(UpdateSiteLocationCommand request, CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated) return Result.Unauthorized();
        var location = await repository.GetSiteLocationAsync(request.SiteId, request.LocId, ct);
        if (location is null) return Result.NotFound();
        if (!AuthorizationRules.CanManageSite(currentUser, location.Site.ClientDatabaseId == 0 ? Guid.Empty : Guid.NewGuid(), location.Site.Id))
        {
            // check authorization via site directly
            var site = await repository.GetSiteAsync(request.SiteId, includeClient: true, ct: ct);
            if (site is null || !AuthorizationRules.CanManageSite(currentUser, site.Client.Id, site.Id))
                return Result.Forbidden();
        }

        var code = request.Code.Trim().ToUpperInvariant();
        var existingLocations = await repository.GetSiteLocationsAsync(request.SiteId, ct);
        if (existingLocations.Any(l => l.Id != request.LocId && l.Code.Equals(code, StringComparison.OrdinalIgnoreCase)))
        {
            return Result.Conflict("Location code already exists for this site.");
        }

        location.Name = request.Name.Trim();
        location.Code = code;
        location.Type = request.Type;
        location.Status = request.Status;
        location.UpdatedAt = DateTimeOffset.UtcNow;

        await uow.SaveChangesAsync(ct);
        await audit.WriteAsync(new(
            currentUser.UserId,
            "SiteLocationUpdated",
            "SiteLocation",
            location.Id.ToString(),
            null,
            request.SiteId,
            $"Updated location '{location.Name}' ({location.Code})"), ct);

        return Result.NoContent();
    }

    public async Task<Result> Handle(DeleteSiteLocationCommand request, CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated) return Result.Unauthorized();
        var location = await repository.GetSiteLocationAsync(request.SiteId, request.LocId, ct);
        if (location is null) return Result.NotFound();

        var site = await repository.GetSiteAsync(request.SiteId, includeClient: true, ct: ct);
        if (site is null || !AuthorizationRules.CanManageSite(currentUser, site.Client.Id, site.Id))
            return Result.Forbidden();

        // Soft-delete/deactivate per requirements (no hard deletes)
        location.Status = "Inactive";
        location.UpdatedAt = DateTimeOffset.UtcNow;

        await uow.SaveChangesAsync(ct);
        await audit.WriteAsync(new(
            currentUser.UserId,
            "SiteLocationDeactivated",
            "SiteLocation",
            location.Id.ToString(),
            site.Client.Id,
            site.Id,
            $"Deactivated location '{location.Name}' ({location.Code})"), ct);

        return Result.NoContent();
    }

    public async Task<Result> Handle(UpdateSiteStatusCommand request, CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated) return Result.Unauthorized();
        var site = await repository.GetSiteAsync(request.SiteId, includeClient: true, tracking: true, ct: ct);
        if (site is null) return Result.NotFound();
        if (!AuthorizationRules.CanManageSite(currentUser, site.Client.Id, site.Id)) return Result.Forbidden();

        site.Status = request.Status;
        site.IsActive = request.Status == "Active";
        site.UpdatedAt = DateTimeOffset.UtcNow;
        site.UpdatedBy = currentUser.UserName;

        await uow.SaveChangesAsync(ct);
        await audit.WriteAsync(new(
            currentUser.UserId,
            site.IsActive ? "SiteActivated" : "SiteDeactivated",
            "Site",
            site.Id.ToString(),
            site.Client.Id,
            site.Id,
            $"Status set to {request.Status}"), ct);

        return Result.NoContent();
    }

    public async Task<Result<IReadOnlyList<SiteAssignedUserDto>>> Handle(GetSiteAssignedUsersQuery request, CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated) return Result<IReadOnlyList<SiteAssignedUserDto>>.Unauthorized();
        var site = await repository.GetSiteAsync(request.SiteId, includeClient: true, tracking: false, ct: ct);
        if (site is null) return Result<IReadOnlyList<SiteAssignedUserDto>>.NotFound();

        var users = await repository.GetSiteAssignedUsersAsync(request.SiteId, ct);
        return Result<IReadOnlyList<SiteAssignedUserDto>>.Success(users);
    }

    public async Task<Result> Handle(AssignUserToSiteCommand request, CancellationToken ct)
    {
        return await sender.Send(new Users.AssignSiteRoleCommand(request.UserId, request.SiteId, request.Role), ct);
    }

    public async Task<Result> Handle(RemoveUserFromSiteCommand request, CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated) return Result.Unauthorized();
        var site = await repository.GetSiteAsync(request.SiteId, includeClient: true, ct: ct);
        if (site is null) return Result.NotFound();
        if (!AuthorizationRules.CanManageSite(currentUser, site.Client.Id, site.Id)) return Result.Forbidden();

        await repository.RemoveSiteUserAssignmentAsync(request.SiteId, request.UserId, ct);
        await audit.WriteAsync(new(
            currentUser.UserId,
            "SiteUserAssignmentRemoved",
            "User",
            request.UserId.ToString(),
            site.Client.Id,
            site.Id), ct);

        return Result.NoContent();
    }
}
