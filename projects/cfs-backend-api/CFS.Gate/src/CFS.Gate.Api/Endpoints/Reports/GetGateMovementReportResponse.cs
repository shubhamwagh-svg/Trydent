using CFS.Gate.Application.Reports.Dto;

namespace CFS.Gate.Api.Endpoints.Reports;

public sealed record GetGateMovementReportResponse(
    IReadOnlyList<GateMovementReportItemDto> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages);
