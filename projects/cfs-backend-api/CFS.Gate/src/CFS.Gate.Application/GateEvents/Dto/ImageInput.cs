namespace CFS.Gate.Application.GateEvents.Dto; 
public sealed record ImageInput(string ImageType,string CameraId,DateTimeOffset CapturedAt,string Image);
