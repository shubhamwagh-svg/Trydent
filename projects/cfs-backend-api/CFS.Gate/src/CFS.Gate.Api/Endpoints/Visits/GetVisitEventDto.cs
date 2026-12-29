namespace CFS.Gate.Api.Endpoints.Visits; 
public sealed record GetVisitEventDto(Guid Id,string SourceEventId,string EventType,string DeviceId,
                                      DateTimeOffset CapturedAt,DateTimeOffset ReceivedAt,Guid? CreatedByUserId,
                                      string DetectedContainerNumber,decimal? DetectedContainerConfidence,
                                      string? DetectedContainerSize,string DetectedTruckNumber,decimal? DetectedTruckConfidence,
                                      IReadOnlyList<GetVisitImageDto> Images,
                                      string? GateStatus = null);
