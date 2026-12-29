namespace CFS.YardOps.Api.Endpoints.ParkingSpots;

public sealed record ImportParkingSpotsResponse(
    int ImportedCount,
    int DeletedCount,
    string FileName
);
