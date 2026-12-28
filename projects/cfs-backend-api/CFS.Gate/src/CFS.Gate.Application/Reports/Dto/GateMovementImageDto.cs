namespace CFS.Gate.Application.Reports.Dto;

public sealed record GateMovementImageDto(
    Guid Id,
    string ImageType,
    string CameraId,
    DateTimeOffset CapturedAt,
    string? ImageUrl,
    int? SizeBytes = null,
    int? Width = null,
    int? Height = null);
