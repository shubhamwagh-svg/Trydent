namespace CFS.Gate.Application.GateEvents.Dto;

public sealed record GateCountsDto(
    Guid ClientId,
    Guid SiteId,
    Guid UserId,
    int TotalGateIn,
    int TotalGateOut,
    int TodayGateIn,
    int TodayGateOut,
    int GateInReviewCount,
    int GateOutReviewCount,
    int GateInOcrVerifiedCount,
    int GateOutOcrVerifiedCount,
    int InReviewCount,
    int OcrVerifiedCount,
    int TotalCount,
    int SiteTotalGateIn = 0,
    int SiteTotalGateOut = 0,
    int SiteTodayGateIn = 0,
    int SiteTodayGateOut = 0,
    int SiteInReviewCount = 0,
    int SiteOcrVerifiedCount = 0,
    int SiteTotalCount = 0,
    int InYard = 0,
    string AvgDwellTime = "0 days",
    int ActiveAlert = 0
)
{
    public int PendingReview => InReviewCount;
    public int OcrVerified => OcrVerifiedCount;
    public int TodayArrivals => TodayGateIn;
    public int TodayDepartures => TodayGateOut;
    public int TotalCheckin => TotalGateIn;
    public int TotalCheckout => TotalGateOut;
}
