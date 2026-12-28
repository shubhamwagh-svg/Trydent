namespace CFS.YardOps.Api.Endpoints.YardEvents;

public sealed class GpsReq
{
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public double? Altitude { get; set; }
    public double? AccuracyMeters { get; set; }
    public string? FixType { get; set; }
    public int? Satellites { get; set; }
    public double? Hdop { get; set; }
    public DateTimeOffset? Timestamp { get; set; }
}
