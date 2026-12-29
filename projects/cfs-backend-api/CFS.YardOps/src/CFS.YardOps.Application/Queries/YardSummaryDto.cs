namespace CFS.YardOps.Application.Queries;

public sealed record YardSummaryDto(
    int TotalBlocks,
    int TotalSlots,
    int Occupied,
    int Available,
    double OccupiedPercentage,
    double AvailablePercentage,
    IReadOnlyList<string> Blocks
);
