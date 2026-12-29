namespace CFS.YardOps.Infrastructure.Tasks;

/// <summary>
/// Configuration for calling CFS.ParkingAI and supplying safe Gate-In metadata defaults.
/// </summary>
public sealed class ParkingAiOptions
{
    public const string Section = "ParkingAI";

    public bool Enabled { get; set; } = true;
    public string BaseUrl { get; set; } = string.Empty;
    public string? ServiceKey { get; set; }
    public int TimeoutMs { get; set; } = 3000;

    public string DefaultCargoType { get; set; } = "DRY";
    public string DefaultHoldType { get; set; } = "NONE";
    public double DefaultWeight20FtKg { get; set; } = 14000;
    public double DefaultWeight40FtKg { get; set; } = 24000;
    public double DefaultWeight45FtKg { get; set; } = 26000;
}
