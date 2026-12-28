using CFS.Gate.Api.Endpoints.Common;

namespace CFS.Gate.Api.Endpoints.GatePasses;

public sealed class GetGatePassesRequest : TenantScopedRequest
{
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 10;
    public string? Search { get; set; }
    public string? ContainerNumber { get; set; }
    public string? GatePassNumber { get; set; }
    public string? GateType { get; set; }
    public string? Status { get; set; }
    public string? ContainerType { get; set; }
    public string? MovementCategory { get; set; }
    public string? SpecialHandling { get; set; }
    public DateTimeOffset? From { get; set; }
    public DateTimeOffset? To { get; set; }
    public string? Sort { get; set; } = "created_desc";
}
