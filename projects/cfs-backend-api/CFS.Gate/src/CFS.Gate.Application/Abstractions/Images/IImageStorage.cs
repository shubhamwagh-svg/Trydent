namespace CFS.Gate.Application.Abstractions.Images;
public interface IImageStorage{Task<StoredImageUpload> 
UploadAsync(ImageUploadRequest request,CancellationToken cancellationToken);
Task DeleteAsync(string storageKey,CancellationToken cancellationToken);}
