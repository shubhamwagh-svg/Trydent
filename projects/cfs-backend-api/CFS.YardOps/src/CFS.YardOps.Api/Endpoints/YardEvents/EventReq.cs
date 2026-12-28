namespace CFS.YardOps.Api.Endpoints.YardEvents;

public sealed class EventReq
{
    public string EventStatus { get; set; } = string.Empty;
    public DateTimeOffset EventTimestamp { get; set; }
}
