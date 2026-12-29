using CFS.Gate.Application.Visits.Dto;

namespace CFS.Gate.Api.Endpoints.Visits;

public sealed record GetVisitResponse(
    Guid Id,
    string VisitId,
    string ContainerNumber,
    decimal? ContainerConfidence,
    string? ContainerSize,
    string TruckNumber,
    decimal? TruckConfidence,
    string? DriverName,
    string? DriverId,
    string Status,
    DateTimeOffset? ArrivedAt,
    DateTimeOffset? DepartedAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<GetVisitEventDto> Events,
    IReadOnlyList<GetVisitContainerDto> Containers,
    string Source = "OCR",
    string? BookingNo = null,
    string? DocsStatus = "Pending",
    string? TaskId = null,
    string? GatePassNo = null,
    string? ReviewStatus = null,
    string? ReviewNotes = null,
    Guid? ReviewedByUserId = null,
    DateTimeOffset? ReviewedAt = null,
    string? SealNo = null,
    string? Notes = null,
    string? Location = null,
    string? GateType = null,
    string? ContainerType = null,
    string? ImportType = null,
    string? IgmNumber = null,
    string? ItemNumber = null,
    bool Hazardous = false,
    bool OnHold = false,
    bool Buffer = false,
    string? Machine = null,
    string? TrailerNumber = null,
    bool DamageFlag = false,
    Guid? LastEditedByUserId = null,
    string? LastEditedByUserName = null,
    DateTimeOffset? LastEditedAt = null,
    IReadOnlyList<VisitAuditDto>? Audits = null,
    string GateStatus = "Active",
    string? ReviewedByUserName = null,
    IReadOnlyList<VisitExceptionDto>? Exceptions = null,
    string? DriverMobile = null,
    string? Transporter = null,
    string? ExpectedContainerNumber = null,
    string? ExpectedTruckNumber = null)
{
    public GetVisitResponse(
        Guid id,
        string visitId,
        string containerNumber,
        decimal? containerConfidence,
        string? containerSize,
        string truckNumber,
        decimal? truckConfidence,
        string? driverName,
        string? driverId,
        string status,
        DateTimeOffset? arrivedAt,
        DateTimeOffset? departedAt,
        DateTimeOffset createdAt,
        DateTimeOffset updatedAt,
        IReadOnlyList<GetVisitEventDto> events)
        : this(id, visitId, containerNumber, containerConfidence, containerSize, truckNumber, truckConfidence, driverName, driverId, status, arrivedAt, departedAt, createdAt, updatedAt, events, [])
    {
    }

    public GetVisitResponse(
        Guid id,
        string visitId,
        string containerNumber,
        decimal? containerConfidence,
        string? containerSize,
        string truckNumber,
        decimal? truckConfidence,
        string? driverName,
        string? driverId,
        string status,
        DateTimeOffset? arrivedAt,
        DateTimeOffset? departedAt,
        DateTimeOffset createdAt,
        DateTimeOffset updatedAt,
        IReadOnlyList<GetVisitEventDto> events,
        IReadOnlyList<GetVisitContainerDto> containers)
        : this(id, visitId, containerNumber, containerConfidence, containerSize, truckNumber, truckConfidence, driverName, driverId, status, arrivedAt, departedAt, createdAt, updatedAt, events, containers, "OCR")
    {
    }
}
