using Ardalis.Result;
using CFS.Admin.Application.Abstractions;
using CFS.Admin.Application.Common;
using CFS.Admin.Domain;
using FluentValidation;
using Mapster;
using MediatR;

namespace CFS.Admin.Application.Clients;

public sealed class CreateClientHandler(IAdminRepository repository, IUnitOfWork uow, ICurrentUser currentUser, IAuditService audit)
    : IRequestHandler<CreateClientCommand, Result<ClientDto>>
{
    public async Task<Result<ClientDto>> Handle(CreateClientCommand request, CancellationToken ct)
    {
        if (!currentUser.IsInRole(SystemRoles.SystemAdmin)) return Result<ClientDto>.Forbidden();

        var code = request.Code?.Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(code))
        {
            var prefix = "CLI";
            if (!string.IsNullOrWhiteSpace(request.Name) && request.Name.Trim().Length >= 3)
            {
                prefix = new string(request.Name.Trim().Where(char.IsLetter).Take(3).ToArray()).ToUpperInvariant();
                if (prefix.Length < 3) prefix = "CLI";
            }
            code = $"{prefix}{Random.Shared.Next(100, 999)}";
            while (await repository.ClientCodeExistsAsync(code, null, ct))
            {
                code = $"{prefix}{Random.Shared.Next(100, 999)}";
            }
        }
        else
        {
            if (await repository.ClientCodeExistsAsync(code, null, ct))
                return Result<ClientDto>.Conflict($"Client code '{code}' already exists.");
        }

        var client = new Client
        {
            Name = request.Name.Trim(),
            Code = code,
            Domain = request.Domain?.Trim(),
            ContactName = request.ContactName?.Trim(),
            ContactEmail = request.ContactEmail?.Trim(),
            ContactPhone = request.ContactPhone?.Trim(),
            PlanId = request.PlanId?.Trim(),
            SubscriptionStart = request.SubscriptionStart,
            SubscriptionEnd = request.SubscriptionEnd,
            Status = request.Status?.Trim() ?? "Active",
            IsActive = (request.Status?.Trim() ?? "Active") == "Active",
            CreatedBy = currentUser.UserName
        };

        repository.AddClient(client);
        await uow.SaveChangesAsync(ct);
        await audit.WriteAsync(new(currentUser.UserId, "ClientCreated", "Client", client.Id.ToString(), client.Id), ct);
        return Result<ClientDto>.Success(client.Adapt<ClientDto>());
    }
}
