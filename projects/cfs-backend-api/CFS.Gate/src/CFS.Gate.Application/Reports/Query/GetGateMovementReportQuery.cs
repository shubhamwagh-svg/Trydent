using CFS.Gate.Application.Common.Models;
using CFS.Gate.Application.Reports.Dto;
using MediatR;

namespace CFS.Gate.Application.Reports.Query;

public sealed record GetGateMovementReportQuery(
    string? VisitNumber = null,
    string? ContainerNumber = null,
    string? TruckNumber = null,
    string? DriverName = null,
    string? DriverId = null,
    string? Status = null,
    DateTimeOffset? From = null,
    DateTimeOffset? To = null,
    DateTimeOffset? GateInFrom = null,
    DateTimeOffset? GateInTo = null,
    DateTimeOffset? GateOutFrom = null,
    DateTimeOffset? GateOutTo = null,
    string? DeviceId = null,
    string? EventType = null,
    Guid? CreatedByUserId = null,
    int Page = 1,
    int PageSize = 50) : IRequest<PagedResult<GateMovementReportItemDto>>;
