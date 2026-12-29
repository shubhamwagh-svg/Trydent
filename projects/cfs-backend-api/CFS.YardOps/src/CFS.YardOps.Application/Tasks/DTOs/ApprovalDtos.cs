namespace CFS.YardOps.Application.Tasks.DTOs;

public sealed record ApprovalDto(
    string Id,
    string? TaskId,
    string ContainerNo,
    string FromSlot,
    string ToSlot,
    string Reason,
    string Status, // PENDING, APPROVED, REJECTED
    string RequestedBy,
    DateTimeOffset CreatedAt,
    string? DecidedBy,
    DateTimeOffset? DecidedAt,
    string? RejectionReason);

public sealed record CreateApprovalResponseDto(
    ApprovalDto Approval,
    TaskDto Task);

