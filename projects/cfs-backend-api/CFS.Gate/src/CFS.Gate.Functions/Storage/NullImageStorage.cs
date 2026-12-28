using CFS.Gate.Application.Abstractions.Images;

namespace CFS.Gate.Functions.Storage;

internal sealed class NullImageStorage : IImageStorage
{
    public Task<StoredImageUpload> UploadAsync(ImageUploadRequest request, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Image storage is not supported in the background functions worker.");

    public Task DeleteAsync(string storageKey, CancellationToken cancellationToken) =>
        Task.CompletedTask;
}
