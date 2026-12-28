namespace CFS.Gate.Application.Features.GatePasses.Commands;

public sealed record ProcessGatePassResult(
    string GatePassNumber,
    string Status,
    DateTimeOffset ProcessedAt,
    string? Message = null);
