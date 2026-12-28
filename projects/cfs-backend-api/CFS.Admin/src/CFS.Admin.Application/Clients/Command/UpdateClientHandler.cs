using Ardalis.Result;
using CFS.Admin.Application.Abstractions;
using CFS.Admin.Application.Common;
using CFS.Admin.Domain;
using FluentValidation;
using Mapster;
using MediatR;

namespace CFS.Admin.Application.Clients;

public sealed class UpdateClientHandler(IAdminRepository repository, IUnitOfWork uow, ICurrentUser currentUser, IAuditService audit)
    : IRequestHandler<UpdateClientCommand, Result>
{
    public async Task<Result> Handle(UpdateClientCommand request, CancellationToken ct)
    {
        if (!currentUser.IsInRole(SystemRoles.SystemAdmin)) return Result.Forbidden();
        var client = await repository.GetClientAsync(request.ClientId, ct: ct);
        if (client is null) return Result.NotFound();

        if (!string.IsNullOrWhiteSpace(request.Code) && request.Code.Trim().ToUpperInvariant() != client.Code)
        {
            var code = request.Code.Trim().ToUpperInvariant();
            if (await repository.ClientCodeExistsAsync(code, client.Id, ct))
                return Result.Conflict($"Client code '{code}' already exists.");
            client.Code = code;
        }

        client.Name = request.Name.Trim();
        if (request.Domain is not null) client.Domain = request.Domain.Trim();
        if (request.ContactName is not null) client.ContactName = request.ContactName.Trim();
        if (request.ContactEmail is not null) client.ContactEmail = request.ContactEmail.Trim();
        if (request.ContactPhone is not null) client.ContactPhone = request.ContactPhone.Trim();
        if (request.PlanId is not null) client.PlanId = request.PlanId.Trim();
        if (request.SubscriptionStart.HasValue) client.SubscriptionStart = request.SubscriptionStart;
        if (request.SubscriptionEnd.HasValue) client.SubscriptionEnd = request.SubscriptionEnd;
        if (!string.IsNullOrWhiteSpace(request.Status))
        {
            client.Status = request.Status.Trim();
            client.IsActive = client.Status == "Active";
            if (!client.IsActive)
            {
                await repository.DeactivateSitesForClientAsync(client.DatabaseId, ct);
            }
        }

        client.UpdatedAt = DateTimeOffset.UtcNow;
        client.UpdatedBy = currentUser.UserName;

        await uow.SaveChangesAsync(ct);
        await audit.WriteAsync(new(currentUser.UserId, "ClientUpdated", "Client", client.Id.ToString(), client.Id), ct);
        return Result.NoContent();
    }
}
