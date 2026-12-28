using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Domain.Enums;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace CFS.YardOps.Application.YardEvents;

public sealed record GetContainerDropYardEventsQuery(string ContainerNumber)
    : IRequest<IReadOnlyList<YardEventDto>>;

public sealed class GetContainerDropYardEventsQueryValidator
    : AbstractValidator<GetContainerDropYardEventsQuery>
{
    public GetContainerDropYardEventsQueryValidator()
    {
        RuleFor(x => x.ContainerNumber)
            .NotEmpty()
            .WithMessage("ContainerNumber is required.");
    }
}

public sealed class GetContainerDropYardEventsHandler(
    IYardOpsDbContext db,
    IRequestContextAccessor ctx,
    IGateArrivalReader? gateArrivalReader = null)
    : IRequestHandler<GetContainerDropYardEventsQuery, IReadOnlyList<YardEventDto>>
{
    internal const int FallbackDropLimit = 5;

    public async Task<IReadOnlyList<YardEventDto>> Handle(
        GetContainerDropYardEventsQuery request,
        CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var normContainer = (request.ContainerNumber ?? string.Empty).Trim().ToUpperInvariant();

        if (string.IsNullOrWhiteSpace(normContainer) ||
            normContainer.StartsWith("UNKNOWN", StringComparison.OrdinalIgnoreCase))
        {
            return [];
        }

        var latestArrivalAt = gateArrivalReader is not null
            ? await gateArrivalReader.GetLatestArrivalAsync(c.ClientId, c.SiteId, normContainer, ct)
            : null;

        var query = db.YardEvents
            .AsNoTracking()
            .Include(x => x.Images)
            .Where(x => x.EventStatus == YardEventStatus.Drop &&
                        x.ContainerNumber != null &&
                        x.ContainerNumber.Trim() != "" &&
                        !x.ContainerNumber.Trim().ToUpper().StartsWith("UNKNOWN") &&
                        x.ContainerNumber.Trim().ToUpper() == normContainer);

        if (c.ClientId != Guid.Empty)
        {
            query = query.Where(x => x.ClientId == c.ClientId);
        }

        if (c.SiteId != Guid.Empty)
        {
            query = query.Where(x => x.SiteId == c.SiteId);
        }

        if (latestArrivalAt.HasValue)
        {
            query = query.Where(x => x.EventTimestamp >= latestArrivalAt.Value);
        }

        var ordered = query
            .OrderByDescending(x => x.EventTimestamp)
            .ThenByDescending(x => x.CreatedAt);

        var events = latestArrivalAt.HasValue
            ? await ordered.ToListAsync(ct)
            : await ordered.Take(FallbackDropLimit).ToListAsync(ct);

        return events.Select(YardEventDtoMapper.MapToDto).ToList();
    }
}
