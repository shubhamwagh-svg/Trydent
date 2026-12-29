namespace CFS.YardOps.Application.Tasks.DTOs;

public sealed record RehandleWeightsDto(
    int TravelDistance,
    int CategoryMatch,
    int StackHeight,
    int DepartureReadiness,
    int HazardReeferCompliance,
    int Reshuffle,
    int OperatorProximity);

public sealed record RehandleSettingsDto(
    string Mode,
    string TempArea,
    int MaxTempHours,
    bool PreferSameBlock,
    bool AvoidCriticalBlocks,
    bool ConsiderVesselSequence,
    RehandleWeightsDto Weights);

