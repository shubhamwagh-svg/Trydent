namespace CFS.Integration.Api.Endpoints.GatePass;

public sealed record GatePassItemResponse(string GatePassNumber, string Status, string? ErrorCode, string? Message);
public sealed record GatePassBatchResponse(
    string CorrelationId,
    int Received,
    int Accepted,
    int Rejected,
    int Duplicates,
    IReadOnlyList<GatePassItemResponse> Items);
