using CFS.YardOps.Domain.Enums;

namespace CFS.YardOps.Domain.Entities;

public sealed class RehandleSettings
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ClientId { get; set; }
    public Guid SiteId { get; set; }

    public RehandleMode Mode { get; set; } = RehandleMode.MINIMIZE_REHANDLES;
    public string TempArea { get; set; } = "TMP-01";
    public int MaxTempHours { get; set; } = 72;
    public bool PreferSameBlock { get; set; } = true;
    public bool AvoidCriticalBlocks { get; set; } = true;
    public bool ConsiderVesselSequence { get; set; } = true;

    // Default JSON weights totalling 100
    public string WeightsJson { get; set; } = "{\"travelDistance\":25,\"categoryMatch\":20,\"stackHeight\":15,\"departureReadiness\":15,\"hazardReeferCompliance\":10,\"reshuffle\":10,\"operatorProximity\":5}";

    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

