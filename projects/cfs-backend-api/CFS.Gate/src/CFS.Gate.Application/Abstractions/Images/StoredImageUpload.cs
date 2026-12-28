namespace CFS.Gate.Application.Abstractions.Images;
public sealed record StoredImageUpload(string StorageKey,string ImageUrl,string ContentType,int SizeBytes,int Width,int Height,byte[] Sha256);
