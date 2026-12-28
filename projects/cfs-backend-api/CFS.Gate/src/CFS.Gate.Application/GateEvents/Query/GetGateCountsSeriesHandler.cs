using CFS.Gate.Application.Abstractions.Persistence;
using CFS.Gate.Application.Abstractions.Security;
using CFS.Gate.Application.Common.Security;
using CFS.Gate.Application.Common.Utils;
using CFS.Gate.Application.GateEvents.Dto;
using MediatR;

namespace CFS.Gate.Application.GateEvents.Query;

public sealed class GetGateCountsSeriesHandler(
    IVisitRepository repository,
    IRequestContextAccessor context) : IRequestHandler<GetGateCountsSeriesQuery, GateCountsSeriesResponse>
{
    public Task<GateCountsSeriesResponse> Handle(GetGateCountsSeriesQuery request, CancellationToken ct)
    {
        var ctx = context.GetRequiredContext(GatePermissions.VisitsRead);
        var normalizedBucket = string.Equals(request.Bucket?.Trim(), "day", StringComparison.OrdinalIgnoreCase)
            ? "day"
            : "hour";

        // Validate timezone early so invalid values return 400 Bad Request cleanly.
        _ = TimeZoneResolver.Resolve(request.Tz);

        return repository.GetGateCountsSeriesAsync(
            ctx.ClientId,
            ctx.SiteId,
            request.From,
            request.To,
            normalizedBucket,
            request.Tz,
            ct);
    }
}
