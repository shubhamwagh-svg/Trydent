using System.Text.Json.Serialization;
using CFS.Admin.Application.Common;

namespace CFS.Admin.Api.Endpoints.Sites;

public sealed class UpdateSiteRequest 
{
    public Guid SiteId { get; set; }
    public Guid ClientId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public string? Type { get; set; }
    public string? Address { get; set; }
    public string? City { get; set; }
    public string? State { get; set; }
    public string? Region { get; set; }
    public string? Country { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public string? ContactEmail { get; set; }
    public string? ContactPhone { get; set; }
    public string? Status { get; set; }
    public string? TimeZone { get; set; }
    public string? OperatingHours { get; set; }
    public string? DateFormat { get; set; }
    public int? DefaultContainerCapacity { get; set; }
    public bool GateOperationEnabled { get; set; } = true;
    public bool NotificationsEnabled { get; set; } = true;

    [JsonConverter(typeof(FlexibleAutoTaskStringConverter))]
    public string? AutoTask { get; set; }
    public string? AutoTaskUpdatedBy { get; set; }
    public string? AutoTaskUpdatedTime { get; set; }
}
