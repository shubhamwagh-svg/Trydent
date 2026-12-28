namespace CFS.YardOps.Application.Tasks.DTOs;

public sealed record GeofencePointDto(double Lat, double Lng);

public sealed record GeofenceDto(
    Guid Id,
    string Name,
    string? LocationType,
    string? ParentName,
    int? Capacity,
    double Latitude1,
    double Longitude1,
    double Latitude2,
    double Longitude2,
    double Latitude3,
    double Longitude3,
    double Latitude4,
    double Longitude4,
    double? CenterLatitude,
    double? CenterLongitude,
    double? CircleRadius,
    string? CircleCenter,
    IReadOnlyList<GeofencePointDto> Coordinates,
    GeofencePointDto? CenterPoint);
