using Ardalis.Result;
using MediatR;

namespace CFS.Admin.Application.Sites;

public sealed record UpdateSiteCommand(
    Guid SiteId,
    Guid ClientId,
    string Name,
    string Code,
    string? Type = null,
    string? Address = null,
    string? City = null,
    string? State = null,
    string? Region = null,
    string? Country = null,
    double? Latitude = null,
    double? Longitude = null,
    string? ContactEmail = null,
    string? ContactPhone = null,
    string? Status = null,
    string? TimeZone = null,
    string? OperatingHours = null,
    string? DateFormat = null,
    int? DefaultContainerCapacity = null,
    bool GateOperationEnabled = true,
    bool NotificationsEnabled = true,
    string? AutoTask = null,
    string? AutoTaskUpdatedBy = null,
    string? AutoTaskUpdatedTime = null) : IRequest<Result>;
