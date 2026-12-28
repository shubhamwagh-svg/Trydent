namespace CFS.Gate.Api.Endpoints.GateEvents;
public sealed record GateEventImageDto(Guid Id,string ImageType,string CameraId,DateTimeOffset CapturedAt,string? ImageUrl,int SizeBytes,int Width,int Height);
