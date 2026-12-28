using CFS.Gate.Application.Visits.Dto;
using MediatR;

namespace CFS.Gate.Application.Visits.Command;

public sealed record CorrectVisitCommand(
    string VisitId,
    string? ContainerNumber,
    string? Size,
    string? TruckNumber,
    string? SealNo,
    string? Notes,
    string? Status = null,
    string? UpdatedBy = null,
    DateTimeOffset? UpdatedAt = null,
    IReadOnlyList<VisitChangeItemInput>? Changes = null) : IRequest<VisitDetailsDto>;

public sealed record ApproveVisitCommand(
    string VisitId,
    string? Notes,
    string? Status = null,
    string? PreviousStatus = null,
    string? UpdatedBy = null,
    DateTimeOffset? UpdatedAt = null,
    string? ContainerNumber = null) : IRequest<VisitDetailsDto>;

public sealed record RejectVisitCommand(
    string VisitId,
    string Reason) : IRequest<VisitDetailsDto>;

public sealed record FlagVisitCommand(
    string VisitId,
    string? Notes) : IRequest<VisitDetailsDto>;

public sealed record BulkApproveVisitsCommand(
    IReadOnlyList<string> VisitIds,
    string? Notes,
    string? Status = null,
    string? PreviousStatus = null,
    string? UpdatedBy = null,
    DateTimeOffset? UpdatedAt = null,
    string? ContainerNumber = null) : IRequest<BulkApproveVisitsResultDto>;

public sealed record BulkApproveVisitsResultDto(
    int ApprovedCount,
    IReadOnlyList<string> ApprovedVisitIds,
    IReadOnlyList<string> FailedVisitIds);

