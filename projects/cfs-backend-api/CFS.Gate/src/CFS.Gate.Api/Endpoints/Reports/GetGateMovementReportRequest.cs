namespace CFS.Gate.Api.Endpoints.Reports;

public sealed record GetGateMovementReportRequest
{
    public string? VisitNumber { get; init; }
    public string? ContainerNumber { get; init; }
    public string? TruckNumber { get; init; }
    public string? DriverName { get; init; }
    public string? DriverId { get; init; }
    public string? Status { get; init; }
    public DateTimeOffset? From { get; init; }
    public DateTimeOffset? To { get; init; }
    public DateTimeOffset? GateInFrom { get; init; }
    public DateTimeOffset? GateInTo { get; init; }
    public DateTimeOffset? GateOutFrom { get; init; }
    public DateTimeOffset? GateOutTo { get; init; }
    public string? DeviceId { get; init; }
    public string? EventType { get; init; }
    public Guid? CreatedByUserId { get; init; }
    public Guid? UserId { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 50;
}
