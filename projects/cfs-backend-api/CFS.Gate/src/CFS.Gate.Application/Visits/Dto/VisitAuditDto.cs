namespace CFS.Gate.Application.Visits.Dto;

public sealed record VisitAuditDto(
    Guid Id,
    Guid VisitId,
    Guid UserId,
    string? UserName,
    string Action,
    string? Notes,
    string? Changes,
    DateTimeOffset CreatedAt,
    string? PreviousStatus = null,
    string? NewStatus = null,
    string? ContainerNumber = null,
    DateTimeOffset? ClientUpdatedAt = null,
    string? ClientUpdatedBy = null,
    string? Source = null);

public sealed record GateEditAuditItemDto(
    Guid Id,
    DateTimeOffset At,
    string ContainerNo,
    string Gate,
    string Field,
    string? OldValue,
    string? NewValue,
    string By,
    Guid VisitId,
    string? VisitNumber,
    string Action,
    string? Notes,
    string? Changes);
