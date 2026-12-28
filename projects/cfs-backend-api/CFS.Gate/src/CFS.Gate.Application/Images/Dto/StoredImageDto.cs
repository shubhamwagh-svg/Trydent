namespace CFS.Gate.Application.Images.Dto; 
public sealed record StoredImageDto(string? ImageUrl,string? StorageKey,byte[]? LegacyData,string ContentType,byte[] Sha256);
