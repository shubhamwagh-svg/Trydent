using MediatR;

namespace CFS.YardOps.Application.ParkingSpots;

public sealed record ImportParkingSpotsCommand(Stream CsvStream, string FileName) : IRequest<ImportParkingSpotsResult>;

public sealed record ImportParkingSpotsResult(int ImportedCount, int DeletedCount, string FileName);