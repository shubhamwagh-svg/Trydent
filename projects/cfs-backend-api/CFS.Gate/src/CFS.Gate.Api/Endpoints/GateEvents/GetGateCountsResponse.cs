using System.Text.Json.Serialization;

namespace CFS.Gate.Api.Endpoints.GateEvents;

public sealed record GetGateCountsResponse(
    [property: JsonPropertyName("clientId")] Guid ClientId,
    [property: JsonPropertyName("siteId")] Guid SiteId,
    [property: JsonPropertyName("userId")] Guid UserId,
    [property: JsonPropertyName("totalGateIn")] int TotalGateIn,
    [property: JsonPropertyName("totalGateOut")] int TotalGateOut,
    [property: JsonPropertyName("GateinReviewCount")] int GateInReviewCount,
    [property: JsonPropertyName("GateOutReviewCount")] int GateOutReviewCount,
    [property: JsonPropertyName("GateinocrVerifiedCount")] int GateInOcrVerifiedCount,
    [property: JsonPropertyName("GateOutocrVerifiedCount")] int GateOutOcrVerifiedCount,
    [property: JsonPropertyName("totalCount")] int TotalCount,
    [property: JsonPropertyName("pendingReview")] int PendingReview,
    [property: JsonPropertyName("ocrVerified")] int OcrVerified = 0,
    [property: JsonPropertyName("activeAlert")] int ActiveAlert = 0
);
