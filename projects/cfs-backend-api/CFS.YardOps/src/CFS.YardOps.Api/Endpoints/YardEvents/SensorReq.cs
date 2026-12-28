namespace CFS.YardOps.Api.Endpoints.YardEvents;

public sealed class SensorReq
{
    public string? SensorType { get; set; }
    public string? SensorId { get; set; }
    public double? DistanceMm { get; set; }
    public bool? PickupDetected { get; set; }
    public bool? DropDetected { get; set; }
    public DateTimeOffset? Timestamp { get; set; }

    // Multi-axis / telemetry fields (e.g. Inclinometer, Wire-Draw)
    public double? Pitch { get; set; }
    public double? Roll { get; set; }
    public double? TiltAngle { get; set; }
    public double? Value { get; set; }
    public string? Unit { get; set; }
    public Dictionary<string, object>? Data { get; set; }
}
