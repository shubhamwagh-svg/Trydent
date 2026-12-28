using Ardalis.Result;
using CFS.Admin.Application.Abstractions;
using CFS.Admin.Application.Common;
using CFS.Admin.Domain;
using FluentValidation;
using MediatR;

namespace CFS.Admin.Application.Sites;

public sealed class UpdateSiteHandler(IAdminRepository repository, IUnitOfWork uow, ICurrentUser currentUser, IAuditService audit)
    : IRequestHandler<UpdateSiteCommand, Result>
{
    public async Task<Result> Handle(UpdateSiteCommand request, CancellationToken ct)
    {
        var site = await repository.GetSiteAsync(request.SiteId, true, ct: ct);
        if (site is null) return Result.NotFound();
        if (request.ClientId != site.Client.Id) return Result.Invalid([new ValidationError(nameof(request.ClientId), "A site cannot be moved to a different client.")]);
        if (!AuthorizationRules.CanManageSite(currentUser, site.Client.Id, site.Id)) return Result.Forbidden();
        var code = request.Code.Trim().ToUpperInvariant();
        if (await repository.SiteCodeExistsAsync(site.ClientDatabaseId, code, site.Id, ct)) return Result.Conflict("Site code already exists for this client.");

        site.Name = request.Name.Trim();
        site.Code = code;
        if (request.Type != null) site.Type = request.Type;
        if (request.Address != null) site.Address = request.Address;
        if (request.City != null) site.City = request.City;
        if (request.State != null) site.State = request.State;
        if (request.Region != null) site.Region = request.Region;
        if (request.Country != null) site.Country = request.Country;
        if (request.Latitude.HasValue) site.Latitude = request.Latitude;
        if (request.Longitude.HasValue) site.Longitude = request.Longitude;
        if (request.ContactEmail != null) site.ContactEmail = request.ContactEmail;
        if (request.ContactPhone != null) site.ContactPhone = request.ContactPhone;
        if (!string.IsNullOrWhiteSpace(request.Status))
        {
            site.Status = request.Status;
            site.IsActive = request.Status == "Active";
        }
        if (request.TimeZone != null) site.TimeZone = request.TimeZone;
        if (request.OperatingHours != null) site.OperatingHours = request.OperatingHours;
        if (request.DateFormat != null) site.DateFormat = request.DateFormat;
        if (request.DefaultContainerCapacity.HasValue) site.DefaultContainerCapacity = request.DefaultContainerCapacity;
        site.GateOperationEnabled = request.GateOperationEnabled;
        site.NotificationsEnabled = request.NotificationsEnabled;

        var normalizedAutoTask = SiteAutoTaskRules.Normalize(request.AutoTask);
        var parsedAutoTaskTime = SiteAutoTaskRules.ParseTimestamp(request.AutoTaskUpdatedTime);
        if (normalizedAutoTask is not null)
        {
            var autoTaskChanged = !string.Equals(site.AutoTask, normalizedAutoTask, StringComparison.OrdinalIgnoreCase);
            site.AutoTask = normalizedAutoTask;

            if (autoTaskChanged)
            {
                site.AutoTaskUpdatedBy = !string.IsNullOrWhiteSpace(request.AutoTaskUpdatedBy)
                    ? request.AutoTaskUpdatedBy.Trim()
                    : currentUser.UserName;
                site.AutoTaskUpdatedTime = parsedAutoTaskTime ?? DateTimeOffset.UtcNow;
            }
            else
            {
                if (!string.IsNullOrWhiteSpace(request.AutoTaskUpdatedBy))
                    site.AutoTaskUpdatedBy = request.AutoTaskUpdatedBy.Trim();
                else if (string.IsNullOrWhiteSpace(site.AutoTaskUpdatedBy))
                    site.AutoTaskUpdatedBy = currentUser.UserName;

                if (parsedAutoTaskTime.HasValue)
                    site.AutoTaskUpdatedTime = parsedAutoTaskTime;
                else if (!site.AutoTaskUpdatedTime.HasValue)
                    site.AutoTaskUpdatedTime = DateTimeOffset.UtcNow;
            }
        }
        else
        {
            if (!string.IsNullOrWhiteSpace(request.AutoTaskUpdatedBy))
                site.AutoTaskUpdatedBy = request.AutoTaskUpdatedBy.Trim();
            if (parsedAutoTaskTime.HasValue)
                site.AutoTaskUpdatedTime = parsedAutoTaskTime;
        }

        site.UpdatedAt = DateTimeOffset.UtcNow;
        site.UpdatedBy = currentUser.UserName;

        await uow.SaveChangesAsync(ct);
        await audit.WriteAsync(new(currentUser.UserId, "SiteUpdated", "Site", site.Id.ToString(), site.Client.Id, site.Id), ct);
        return Result.NoContent();
    }
}
