namespace CFS.YardOps.Application.Abstractions;

/// <summary>
/// Request payload for requesting an AI-recommended destination slot from CFS.ParkingAI.
/// </summary>
public sealed record ParkingAiRecommendRequest(
    Guid ClientId,
    Guid SiteId,
    string ContainerNumber,
    int SizeFeet,
    string? CargoType = null,
    double? WeightKg = null,
    string? HoldType = null,
    string? ContainerType = null,
    string? MovementCategory = null,
    string? SpecialHandling = null,
    string? TaskType = "DROP",
    int TopK = 5,
    string? AuthorizationHeader = null,
    IReadOnlyList<string>? ExcludeLocations = null);

/// <summary>
/// Candidate yard destination slot returned by CFS.ParkingAI.
/// </summary>
public sealed record ParkingAiCandidateResult(
    string ParkingLocation,
    double AiScore,
    string? MatchedRuleId = null,
    string? MatchedRuleName = null,
    string? Explanation = null);

/// <summary>
/// Result returned by CFS.ParkingAI for a destination recommendation request.
/// </summary>
public sealed record ParkingAiRecommendResult(
    string Status,
    IReadOnlyList<ParkingAiCandidateResult> Candidates,
    string? AiRationale = null);

/// <summary>
/// Client abstraction for retrieving AI-suggested yard destinations from CFS.ParkingAI.
/// </summary>
public interface IParkingAiClient
{
    Task<ParkingAiRecommendResult?> RecommendGateInLocationAsync(
        ParkingAiRecommendRequest request,
        CancellationToken ct);
}

/// <summary>
/// No-op implementation used when CFS.ParkingAI integration is not registered (e.g. unit tests).
/// </summary>
public sealed class NullParkingAiClient : IParkingAiClient
{
    public static readonly NullParkingAiClient Instance = new();

    private NullParkingAiClient()
    {
    }

    public Task<ParkingAiRecommendResult?> RecommendGateInLocationAsync(
        ParkingAiRecommendRequest request,
        CancellationToken ct) =>
        Task.FromResult<ParkingAiRecommendResult?>(null);
}
