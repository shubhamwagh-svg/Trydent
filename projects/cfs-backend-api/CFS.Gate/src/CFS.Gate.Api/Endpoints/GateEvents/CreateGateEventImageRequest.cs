using System.Text.Json.Serialization;

namespace CFS.Gate.Api.Endpoints.GateEvents; 
public sealed class CreateGateEventImageRequest 
{
    [JsonPropertyName("ImageType")] 
    public string ImageType { get; set; } = string.Empty; 
    
    [JsonPropertyName("CameraId")] 
    public string CameraId { get; set; } = string.Empty; 
    
    [JsonPropertyName("CapturedAt")] 
    public DateTimeOffset CapturedAt { get; set; } 
    
    [JsonPropertyName("Image")] 
    public string Image { get; set; } = string.Empty; 
}
