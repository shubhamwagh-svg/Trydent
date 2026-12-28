using CFS.Gate.Application.Visits.Dto;

namespace CFS.Gate.Api.Endpoints.Visits;

public sealed record SearchVisitItemDto(
    string VisitId,
    string ContainerNumber,
    decimal? ContainerConfidence,
    string? ContainerSize,
    string TruckNumber,
    decimal? TruckConfidence,
    string? DriverName,
    string? DriverId,
    string Status,
    DateTimeOffset CreatedAt,
    IReadOnlyList<SearchVisitEventDto> Events,
    IReadOnlyList<GetVisitContainerDto> Containers,
    string Source = "OCR",
    string? BookingNo = null,
    string? DocsStatus = "Pending",
    string? TaskId = null,
    string? GatePassNo = null,
    string? ReviewStatus = null,
    string? Location = null,
    string? GateType = null,
    bool DamageFlag = false,
    Guid? CreatedByUserId = null,
    string GateStatus = "Active",
    DateTimeOffset? ReviewedAt = null,
    string? ReviewedByUserName = null,
    IReadOnlyList<VisitExceptionDto>? Exceptions = null,
    string? DriverMobile = null,
    string? Transporter = null)
{
    public SearchVisitItemDto(
        string visitId,
        string containerNumber,
        decimal? containerConfidence,
        string? containerSize,
        string truckNumber,
        decimal? truckConfidence,
        string? driverName,
        string? driverId,
        string status,
        DateTimeOffset createdAt,
        IReadOnlyList<SearchVisitEventDto> events)
        : this(visitId, containerNumber, containerConfidence, containerSize, truckNumber, truckConfidence, driverName, driverId, status, createdAt, events, [])
    {
    }

    public SearchVisitItemDto(
        string visitId,
        string containerNumber,
        decimal? containerConfidence,
        string? containerSize,
        string truckNumber,
        decimal? truckConfidence,
        string? driverName,
        string? driverId,
        string status,
        DateTimeOffset createdAt,
        IReadOnlyList<SearchVisitEventDto> events,
        IReadOnlyList<GetVisitContainerDto> containers)
        : this(visitId, containerNumber, containerConfidence, containerSize, truckNumber, truckConfidence, driverName, driverId, status, createdAt, events, containers, "OCR")
    {
    }
}
