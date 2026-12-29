using Ardalis.Result;
using CFS.Admin.Application.Abstractions;
using CFS.Admin.Application.Common;
using CFS.Admin.Domain;
using FluentValidation;
using Mapster;
using MediatR;

namespace CFS.Admin.Application.Clients;

public sealed class GetClientsHandler(IAdminRepository repository, ICurrentUser currentUser)
    : IRequestHandler<GetClientsQuery, Result<IReadOnlyList<ClientDto>>>
{
    public async Task<Result<IReadOnlyList<ClientDto>>> Handle(GetClientsQuery request, CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated) return Result<IReadOnlyList<ClientDto>>.Unauthorized();
        IReadOnlyList<Client> clients;
        if (currentUser.IsInRole(SystemRoles.SystemAdmin))
            clients = await repository.GetAllClientsAsync(ct);
        else if (currentUser.IsInRole(SystemRoles.ClientAdmin))
        {
            var user = await repository.GetUserAsync(currentUser.UserId, ct: ct);
            if (user is null) return Result<IReadOnlyList<ClientDto>>.Unauthorized();
            var accessible = await repository.GetAccessibleClientsAsync(user.DatabaseId, ct);
            clients = accessible.Where(x => AuthorizationRules.CanManageClient(currentUser, x.Id)).ToList();
        }
        else
            return Result<IReadOnlyList<ClientDto>>.Forbidden();
        return Result<IReadOnlyList<ClientDto>>.Success(clients.OrderBy(x => x.Name).Select(x => new ClientDto(x.Id, x.Name, x.IsActive)).ToList());
    }
}
