using CFS.YardOps.Application.Common;
using CFS.YardOps.Application.ParkingSpots;
using FastEndpoints;
using MediatR;

namespace CFS.YardOps.Api.Endpoints.ParkingSpots;

public sealed class ImportParkingSpotsEndpoint(ISender sender) : Endpoint<ImportParkingSpotsRequest, ImportParkingSpotsResponse>
{
    public override void Configure()
    {
        Post("api/parking-spots/import");
        AllowFileUploads();
        Policies("yard-maps.manage");
        Tags("parking-spots");
    }

    public override async Task HandleAsync(ImportParkingSpotsRequest r, CancellationToken ct)
    {
        if (r.File is null || r.File.Length == 0)
        {
            throw new BadRequestException("CSV file is required.");
        }

        if (!Path.GetExtension(r.File.FileName).Equals(".csv", StringComparison.OrdinalIgnoreCase))
        {
            throw new BadRequestException("Only CSV files are supported.");
        }

        await using var s = r.File.OpenReadStream();
        var result = await sender.Send(new ImportParkingSpotsCommand(s, r.File.FileName), ct);
        var response = new ImportParkingSpotsResponse(result.ImportedCount, result.DeletedCount, result.FileName);

        await Send.OkAsync(response, ct);
    }
}
