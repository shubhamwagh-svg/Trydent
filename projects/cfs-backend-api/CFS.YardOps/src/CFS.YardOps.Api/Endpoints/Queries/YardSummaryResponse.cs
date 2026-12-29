namespace CFS.YardOps.Api.Endpoints.Queries;

public sealed record YardSummaryResponse(
    int TotalBlocks,
    int TotalSlots,
    int Occupied,
    int Available,
    double OccupiedPercentage,
    double AvailablePercentage,
    IReadOnlyList<string> Blocks
);
