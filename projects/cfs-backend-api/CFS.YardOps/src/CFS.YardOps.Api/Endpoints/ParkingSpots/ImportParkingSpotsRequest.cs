namespace CFS.YardOps.Api.Endpoints.ParkingSpots;

public sealed class ImportParkingSpotsRequest
{
    public IFormFile File { get; set; } = null!;
}
