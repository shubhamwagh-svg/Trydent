namespace CFS.Integration.Application.GatePass.Dto;

public sealed record GatePassBatchResult(
    string CorrelationId,
    int Received,
    int Accepted,
    int Rejected,
    int Duplicates,
    IReadOnlyList<GatePassItemResult> Items);
