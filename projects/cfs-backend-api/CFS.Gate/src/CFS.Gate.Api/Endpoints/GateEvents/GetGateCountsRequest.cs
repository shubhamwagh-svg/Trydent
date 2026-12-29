using CFS.Gate.Api.Endpoints.Common;

namespace CFS.Gate.Api.Endpoints.GateEvents;

public sealed class GetGateCountsRequest : TenantScopedRequest
{
    public Guid? UserId { get; set; }
    public Guid? CreatedByUserId { get; set; }
    public DateTimeOffset? Date { get; set; }
    public DateTimeOffset? From { get; set; }
    public DateTimeOffset? To { get; set; }
    public DateTimeOffset? EventFrom { get; set; }
    public DateTimeOffset? EventTo { get; set; }
    public bool? FilterByUser { get; set; }
}
