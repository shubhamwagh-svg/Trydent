namespace CFS.Gate.Application.GateEvents.Dto; 
public sealed record ImageSummaryDto(Guid Id,string ImageType,string CameraId,DateTimeOffset CapturedAt,string? ImageUrl,int SizeBytes,int Width,int Height);
