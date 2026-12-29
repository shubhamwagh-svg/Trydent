using CFS.Gate.Api.Endpoints.Common;

namespace CFS.Gate.Api.Endpoints.Visits;

public sealed class SearchVisitsRequest : TenantScopedRequest
{
    public string? VisitNumber { get; set; }
    public string? ContainerNumber { get; set; }
    public string? TruckNumber { get; set; }
    public string? Status { get; set; }
    public DateTimeOffset? From { get; set; }
    public DateTimeOffset? To { get; set; }
    public DateTimeOffset? EventFrom { get; set; }
    public DateTimeOffset? EventTo { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 50;
    public Guid? CreatedByUserId { get; set; }
    public Guid? UserId { get; set; }
    public string? EventType { get; set; }
    public string? Direction { get; set; }
    public bool? IncludeImages { get; set; } = false;
    public string? Search { get; set; }
    public string? GateStatus { get; set; }
    public string? Size { get; set; }
    public decimal? MinConfidence { get; set; }
    public decimal? MaxConfidence { get; set; }
    public string? ExceptionType { get; set; }
    public string? Sort { get; set; }
}

