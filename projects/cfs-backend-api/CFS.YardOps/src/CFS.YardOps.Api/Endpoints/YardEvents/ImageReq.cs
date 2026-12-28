namespace CFS.YardOps.Api.Endpoints.YardEvents;

public sealed class ImageReq
{
    public string ImageType { get; set; } = string.Empty;
    public string CameraId { get; set; } = string.Empty;
    public DateTimeOffset CapturedAt { get; set; }
    public string Image { get; set; } = string.Empty;
}
