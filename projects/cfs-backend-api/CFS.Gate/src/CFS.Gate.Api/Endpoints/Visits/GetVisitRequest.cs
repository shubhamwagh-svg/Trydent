using CFS.Gate.Api.Endpoints.Common;

namespace CFS.Gate.Api.Endpoints.Visits;

public sealed class GetVisitRequest : TenantScopedRequest
{
    public string VisitId { get; set; } = null!;
    public string? EventType { get; set; }
}
