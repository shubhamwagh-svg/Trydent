using CFS.Gate.Application.Visits.Dto;
using MediatR;

namespace CFS.Gate.Application.Visits.Query;

public sealed record GetVisitQuery(string VisitId, string? EventType = null) : IRequest<VisitDetailsDto?>;
