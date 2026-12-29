using Ardalis.Result;
using CFS.Admin.Application.Abstractions;
using CFS.Admin.Application.Common;
using CFS.Admin.Domain;
using FluentValidation;
using Mapster;
using MediatR;

namespace CFS.Admin.Application.Sites;

public sealed class CreateSiteHandler(IAdminRepository repository, IUnitOfWork uow, ICurrentUser currentUser, IAuditService audit)
    : IRequestHandler<CreateSiteCommand, Result<SiteDto>>
{
    public async Task<Result<SiteDto>> Handle(CreateSiteCommand request, CancellationToken ct)
    {
        var client = await repository.GetClientAsync(request.ClientId, ct: ct);
        if (client is null || !client.IsActive) return Result<SiteDto>.NotFound();
        if (!AuthorizationRules.CanManageClient(currentUser, client.Id)) return Result<SiteDto>.Forbidden();
        var code = request.Code.Trim().ToUpperInvariant();
        if (await repository.SiteCodeExistsAsync(client.DatabaseId, code, ct: ct)) return Result<SiteDto>.Conflict("Site code already exists for this client.");

        var normalizedAutoTask = SiteAutoTaskRules.Normalize(request.AutoTask) ?? SiteAutoTaskRules.DefaultValue;
        var autoTaskUpdatedBy = !string.IsNullOrWhiteSpace(request.AutoTaskUpdatedBy)
            ? request.AutoTaskUpdatedBy.Trim()
            : currentUser.UserName;
        var autoTaskUpdatedTime = SiteAutoTaskRules.ParseTimestamp(request.AutoTaskUpdatedTime) ?? DateTimeOffset.UtcNow;

        var site = new Site
        {
            ClientDatabaseId = client.DatabaseId,
            Client = client,
            Name = request.Name.Trim(),
            Code = code,
            Type = request.Type,
            Address = request.Address,
            City = request.City,
            State = request.State,
            Region = request.Region,
            Country = request.Country,
            Latitude = request.Latitude,
            Longitude = request.Longitude,
            ContactEmail = request.ContactEmail,
            ContactPhone = request.ContactPhone,
            Status = string.IsNullOrWhiteSpace(request.Status) ? "Active" : request.Status,
            TimeZone = request.TimeZone,
            OperatingHours = request.OperatingHours,
            DateFormat = request.DateFormat,
            DefaultContainerCapacity = request.DefaultContainerCapacity,
            GateOperationEnabled = request.GateOperationEnabled,
            NotificationsEnabled = request.NotificationsEnabled,
            AutoTask = normalizedAutoTask,
            AutoTaskUpdatedBy = autoTaskUpdatedBy,
            AutoTaskUpdatedTime = autoTaskUpdatedTime,
            IsActive = request.Status != "Inactive",
            CreatedBy = currentUser.UserName,
            UpdatedBy = currentUser.UserName
        };

        repository.AddSite(site);
        await uow.SaveChangesAsync(ct);
        await audit.WriteAsync(new(currentUser.UserId, "SiteCreated", "Site", site.Id.ToString(), client.Id, site.Id), ct);
        return Result<SiteDto>.Success(new SiteDto(
            site.Id,
            site.Name,
            site.Code,
            site.IsActive,
            site.AutoTask,
            site.AutoTaskUpdatedBy,
            site.AutoTaskUpdatedTime));
    }
}
