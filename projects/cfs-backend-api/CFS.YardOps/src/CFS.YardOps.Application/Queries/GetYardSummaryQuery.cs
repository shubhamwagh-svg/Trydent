using MediatR;

namespace CFS.YardOps.Application.Queries;

public sealed record GetYardSummaryQuery : IRequest<YardSummaryDto>;
