using Ardalis.Result;
using CFS.Admin.Application.Abstractions;
using CFS.Admin.Application.Common;
using CFS.Admin.Domain;
using MediatR;

namespace CFS.Admin.Application.Clients;

public sealed record GetClientsPagedQuery(ClientQueryFilter Filter)
    : IRequest<Result<Common.PagedResult<ClientDetailDto>>>;

public sealed record GetClientsSummaryQuery(DateTimeOffset? From = null, DateTimeOffset? To = null)
    : IRequest<Result<ClientSummaryCountsDto>>;

public sealed record GetClientDetailQuery(Guid Id)
    : IRequest<Result<ClientDetailDto>>;

public sealed record GetClientSitesQuery(Guid Id)
    : IRequest<Result<IReadOnlyList<ClientSiteSummaryDto>>>;

public sealed record UpdateClientLogoCommand(Guid ClientId, string? LogoKey)
    : IRequest<Result<string?>>;

public sealed record UpdateClientStatusCommand(Guid ClientId, string Status)
    : IRequest<Result>;

public sealed class ClientTenantHandlers(
    IAdminRepository repository,
    IUnitOfWork uow,
    ICurrentUser currentUser,
    IAuditService audit)
    : IRequestHandler<GetClientsPagedQuery, Result<Common.PagedResult<ClientDetailDto>>>,
      IRequestHandler<GetClientsSummaryQuery, Result<ClientSummaryCountsDto>>,
      IRequestHandler<GetClientDetailQuery, Result<ClientDetailDto>>,
      IRequestHandler<GetClientSitesQuery, Result<IReadOnlyList<ClientSiteSummaryDto>>>,
      IRequestHandler<UpdateClientLogoCommand, Result<string?>>,
      IRequestHandler<UpdateClientStatusCommand, Result>
{
    public async Task<Result<Common.PagedResult<ClientDetailDto>>> Handle(GetClientsPagedQuery request, CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated) return Result<Common.PagedResult<ClientDetailDto>>.Unauthorized();
        if (!currentUser.IsInRole(SystemRoles.SystemAdmin) && !currentUser.IsInRole(SystemRoles.ClientAdmin))
            return Result<Common.PagedResult<ClientDetailDto>>.Forbidden();

        var result = await repository.GetClientsPagedAsync(request.Filter, ct);
        return Result<Common.PagedResult<ClientDetailDto>>.Success(result);
    }

    public async Task<Result<ClientSummaryCountsDto>> Handle(GetClientsSummaryQuery request, CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated) return Result<ClientSummaryCountsDto>.Unauthorized();
        if (!currentUser.IsInRole(SystemRoles.SystemAdmin))
            return Result<ClientSummaryCountsDto>.Forbidden();

        var result = await repository.GetClientsSummaryAsync(request.From, request.To, ct);
        return Result<ClientSummaryCountsDto>.Success(result);
    }

    public async Task<Result<ClientDetailDto>> Handle(GetClientDetailQuery request, CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated) return Result<ClientDetailDto>.Unauthorized();
        if (!AuthorizationRules.CanManageClient(currentUser, request.Id))
            return Result<ClientDetailDto>.Forbidden();

        var client = await repository.GetClientDetailAsync(request.Id, ct);
        if (client is null) return Result<ClientDetailDto>.NotFound();

        return Result<ClientDetailDto>.Success(client);
    }

    public async Task<Result<IReadOnlyList<ClientSiteSummaryDto>>> Handle(GetClientSitesQuery request, CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated) return Result<IReadOnlyList<ClientSiteSummaryDto>>.Unauthorized();
        if (!AuthorizationRules.CanManageClient(currentUser, request.Id))
            return Result<IReadOnlyList<ClientSiteSummaryDto>>.Forbidden();

        var client = await repository.GetClientDetailAsync(request.Id, ct);
        if (client is null) return Result<IReadOnlyList<ClientSiteSummaryDto>>.NotFound();

        return Result<IReadOnlyList<ClientSiteSummaryDto>>.Success(client.Sites);
    }

    public async Task<Result<string?>> Handle(UpdateClientLogoCommand request, CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated) return Result<string?>.Unauthorized();
        if (!AuthorizationRules.CanManageClient(currentUser, request.ClientId))
            return Result<string?>.Forbidden();

        var client = await repository.GetClientAsync(request.ClientId, tracking: true, ct);
        if (client is null) return Result<string?>.NotFound();

        client.LogoKey = request.LogoKey;
        client.UpdatedAt = DateTimeOffset.UtcNow;
        client.UpdatedBy = currentUser.UserName;
        await uow.SaveChangesAsync(ct);

        await audit.WriteAsync(new(
            currentUser.UserId,
            request.LogoKey is null ? "ClientLogoRemoved" : "ClientLogoUpdated",
            "Client",
            client.Id.ToString(),
            client.Id), ct);

        return Result<string?>.Success(client.LogoKey);
    }

    public async Task<Result> Handle(UpdateClientStatusCommand request, CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated) return Result.Unauthorized();
        if (!currentUser.IsInRole(SystemRoles.SystemAdmin))
            return Result.Forbidden();

        var client = await repository.GetClientAsync(request.ClientId, tracking: true, ct);
        if (client is null) return Result.NotFound();

        client.Status = request.Status;
        client.IsActive = request.Status == "Active";
        client.UpdatedAt = DateTimeOffset.UtcNow;
        client.UpdatedBy = currentUser.UserName;

        if (!client.IsActive)
        {
            await repository.DeactivateSitesForClientAsync(client.DatabaseId, ct);
        }

        await uow.SaveChangesAsync(ct);
        await audit.WriteAsync(new(
            currentUser.UserId,
            client.IsActive ? "ClientActivated" : "ClientSuspended",
            "Client",
            client.Id.ToString(),
            client.Id,
            Detail: $"Status set to {request.Status}"), ct);

        return Result.Success();
    }
}
