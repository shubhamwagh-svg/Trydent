using System.Globalization;
using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Common;
using CFS.YardOps.Domain.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualBasic.FileIO;
using NetTopologySuite.Geometries;

namespace CFS.YardOps.Application.ParkingSpots;

public sealed class ImportParkingSpotsHandler(
    IYardOpsDbContext db,
    IRequestContextAccessor context) : IRequestHandler<ImportParkingSpotsCommand, ImportParkingSpotsResult>
{
    public async Task<ImportParkingSpotsResult> Handle(ImportParkingSpotsCommand request, CancellationToken ct)
    {
        var ctx = context.GetRequiredContext();
        if (await db.ContainerPlacements.AnyAsync(x => x.ClientId == ctx.ClientId && x.SiteId == ctx.SiteId && x.RemovedAt == null, ct))
        {
            throw new ConflictException("Parking spots cannot be replaced while the site has active container placements. Clear/move active containers first.");
        }

        var parsed = Parse(request.CsvStream, ctx.ClientId, ctx.SiteId);
        if (parsed.Count == 0)
        {
            throw new BadRequestException("CSV contains no valid parking spot rows.");
        }

        var duplicates = parsed
            .GroupBy(x => new { x.Bay, x.RowCode, x.StackNumber })
            .FirstOrDefault(g => g.Count() > 1);

        if (duplicates is not null)
        {
            throw new BadRequestException($"Duplicate parking spot found for {duplicates.Key.Bay}-{duplicates.Key.StackNumber}-{duplicates.Key.RowCode}.");
        }

        var old = await db.ParkingSpots
            .Where(x => x.ClientId == ctx.ClientId && x.SiteId == ctx.SiteId)
            .ToListAsync(ct);

        db.ParkingSpots.RemoveRange(old);
        db.ParkingSpots.AddRange(parsed);
        await db.SaveChangesAsync(ct);
        YardOpsSiteReadCache.InvalidateSite(ctx.ClientId, ctx.SiteId);

        return new(parsed.Count, old.Count, request.FileName);
    }

    private static List<ParkingSpot> Parse(Stream stream, Guid clientId, Guid siteId)
    {
        using var parser = new TextFieldParser(stream)
        {
            TextFieldType = FieldType.Delimited,
            HasFieldsEnclosedInQuotes = true,
            TrimWhiteSpace = true
        };
        parser.SetDelimiters(",");

        if (parser.EndOfData)
        {
            return [];
        }

        var headers = parser.ReadFields() ?? [];
        var map = headers
            .Select((h, i) => (h: h.Trim(), i))
            .ToDictionary(x => x.h, x => x.i, StringComparer.OrdinalIgnoreCase);

        int GetIndex(string n) => map.TryGetValue(n, out var i) ? i : -1;

        var coordinateColumns = new[]
        {
            "Latitude 1", "Longitude 1", "Latitude 2", "Longitude 2",
            "Latitude 3", "Longitude 3", "Latitude 4", "Longitude 4"
        };

        foreach (var h in coordinateColumns)
        {
            if (GetIndex(h) < 0)
            {
                throw new BadRequestException($"CSV is missing required column '{h}'.");
            }
        }

        var hasExplicitNomenclature = GetIndex("Bay") >= 0 && GetIndex("Stack") >= 0 && GetIndex("Row") >= 0;
        if (!hasExplicitNomenclature && GetIndex("Name") < 0)
        {
            throw new BadRequestException("CSV must contain Bay, Stack and Row columns. For backward-compatible imports, Name may contain Bay-Stack-Row.");
        }

        var list = new List<ParkingSpot>();
        var csvRow = 1;

        while (!parser.EndOfData)
        {
            csvRow++;
            var f = parser.ReadFields();
            if (f is null || f.All(string.IsNullOrWhiteSpace))
            {
                continue;
            }

            string Value(string n) => GetIndex(n) >= 0 && GetIndex(n) < f.Length ? f[GetIndex(n)].Trim() : "";

            double ParseDouble(string n) => double.TryParse(
                Value(n),
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out var d)
                ? d
                : throw new BadRequestException($"Invalid {n} at CSV row {csvRow}.");

            var (bay, stack, rowCode) = hasExplicitNomenclature
                ? ParseExplicitNomenclature(Value("Bay"), Value("Stack"), Value("Row"), csvRow)
                : ParseNameNomenclature(Value("Name"), csvRow);

            if (!ParkingStackRules.IsValidPhysical20FtStack(stack))
            {
                throw new BadRequestException($"Invalid physical Stack '{stack}' at CSV row {csvRow}. Physical 20FT stacks must be positive odd numbers (1, 3, 5, 7, ...). ");
            }

            var coords = new[]
            {
                new Coordinate(ParseDouble("Longitude 1"), ParseDouble("Latitude 1")),
                new Coordinate(ParseDouble("Longitude 2"), ParseDouble("Latitude 2")),
                new Coordinate(ParseDouble("Longitude 3"), ParseDouble("Latitude 3")),
                new Coordinate(ParseDouble("Longitude 4"), ParseDouble("Latitude 4"))
            };

            var ring = new[] { coords[0], coords[1], coords[2], coords[3], coords[0] };
            var poly = new Polygon(new LinearRing(ring)) { SRID = 4326 };

            if (!poly.IsValid || poly.Area <= 0)
            {
                throw new BadRequestException($"Invalid parking polygon at CSV row {csvRow} ({bay}-{stack}-{rowCode}).");
            }

            Point? center;
            if (double.TryParse(Value("Longitude 5"), NumberStyles.Float, CultureInfo.InvariantCulture, out var lon5) &&
                double.TryParse(Value("Latitude 5"), NumberStyles.Float, CultureInfo.InvariantCulture, out var lat5))
            {
                center = new Point(lon5, lat5) { SRID = 4326 };
            }
            else
            {
                center = poly.Centroid;
                center.SRID = 4326;
            }

            var maxTier = 4;
            if (!string.IsNullOrWhiteSpace(Value("MaxTier")))
            {
                if (!int.TryParse(Value("MaxTier"), NumberStyles.Integer, CultureInfo.InvariantCulture, out maxTier) || maxTier <= 0)
                {
                    throw new BadRequestException($"Invalid MaxTier at CSV row {csvRow}. MaxTier must be a positive integer.");
                }
            }

            list.Add(new ParkingSpot
            {
                ClientId = clientId,
                SiteId = siteId,
                SourceRowNumber = csvRow - 1,
                Bay = bay,
                StackNumber = stack,
                RowCode = rowCode,
                Name = ParkingLocationName.CreateBase(bay, stack, rowCode),
                Boundary = poly,
                Center = center,
                MaxTier = maxTier,
                IsActive = true
            });
        }

        return list;
    }

    private static (string Bay, int Stack, string RowCode) ParseExplicitNomenclature(string bay, string stackValue, string rowCode, int csvRow)
    {
        if (!int.TryParse(stackValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out var stack))
        {
            throw new BadRequestException($"Invalid Stack at CSV row {csvRow}.");
        }

        return (ParkingLocationName.NormalizeCode(bay), stack, ParkingLocationName.NormalizeCode(rowCode));
    }

    private static (string Bay, int Stack, string RowCode) ParseNameNomenclature(string name, int csvRow)
    {
        var parts = name.Split('-', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length is not (3 or 4) || !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var stack))
        {
            throw new BadRequestException($"Invalid Name at CSV row {csvRow}. Expected Bay-Stack-Row, for example A-1-A.");
        }

        return (ParkingLocationName.NormalizeCode(parts[0]), stack, ParkingLocationName.NormalizeCode(parts[2]));
    }
}
