using CFS.Gate.Application.GateEvents.Dto;
using MediatR;

namespace CFS.Gate.Application.GateEvents.Query;

public sealed record GetGateCountsSeriesQuery(
    DateTimeOffset? From = null,
    DateTimeOffset? To = null,
    string Bucket = "hour",
    string? Tz = null) : IRequest<GateCountsSeriesResponse>;
