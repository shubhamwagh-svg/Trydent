using System.Text.Json.Serialization;

namespace CFS.Gate.Api.Endpoints.Visits;

public sealed record SearchVisitsResponse(
    IReadOnlyList<SearchVisitItemDto> Items,
    int Page,
    int PageSize,
    int TotalCount,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? VisitCount = null)
{
    public int TotalPages => TotalCount == 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);
}
