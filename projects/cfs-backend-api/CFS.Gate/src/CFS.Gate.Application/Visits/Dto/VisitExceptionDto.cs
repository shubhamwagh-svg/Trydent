namespace CFS.Gate.Application.Visits.Dto;

public sealed record VisitExceptionDto(
    string Type,
    string Detail,
    string Severity);

public sealed record VisitExceptionsCountDto(
    int Any,
    int UnmatchedOcr,
    int LowConfidence,
    int Damaged,
    int NoGatePass,
    int WrongContainer,
    int DocumentMismatch);

public sealed record VisitTabsCountsDto(
    int All,
    int Active,
    int Pending,
    VisitExceptionsCountDto Exceptions,
    int Reviewed = 0,
    int Manual = 0);

public sealed record VisitChangeItemInput(
    string Field,
    string? OldValue,
    string? NewValue);
