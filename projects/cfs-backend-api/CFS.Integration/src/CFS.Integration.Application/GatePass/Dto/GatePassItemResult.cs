namespace CFS.Integration.Application.GatePass.Dto;

public sealed record GatePassItemResult(
    string GatePassNumber,
    string Status,
    string? ErrorCode = null,
    string? Message = null);
