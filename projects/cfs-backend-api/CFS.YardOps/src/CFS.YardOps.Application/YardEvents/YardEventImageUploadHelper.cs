using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Domain.Entities;

namespace CFS.YardOps.Application.YardEvents;

internal sealed record UploadedYardEventImage(ImageInput Input, StoredImage Stored);

/// <summary>
/// Shared helper for uploading yard event images concurrently outside database transactions,
/// upserting image records onto an existing event, and cleaning up blobs best-effort on failure.
/// </summary>
internal static class YardEventImageUploadHelper
{
    public static async Task<IReadOnlyList<UploadedYardEventImage>> UploadImagesAsync(
        IImageStorage imageStorage,
        IReadOnlyList<ImageInput>? images,
        Guid clientId,
        Guid siteId,
        string visitId,
        Guid yardEventId,
        string containerNumber,
        CancellationToken ct)
    {
        if (images is null || images.Count == 0)
        {
            return [];
        }

        var tasks = new List<Task<UploadedYardEventImage?>>(images.Count);
        Exception? lastError = null;
        foreach (var input in images)
        {
            if (string.IsNullOrWhiteSpace(input.Image))
            {
                continue;
            }

            tasks.Add(UploadSingleAsync(
                imageStorage,
                input,
                clientId,
                siteId,
                visitId,
                yardEventId,
                containerNumber,
                ct));
        }

        if (tasks.Count == 0)
        {
            return [];
        }

        var results = await Task.WhenAll(tasks);
        var uploaded = new List<UploadedYardEventImage>(results.Length);
        foreach (var item in results)
        {
            if (item is not null)
            {
                uploaded.Add(item);
            }
        }

        // Only throw if EVERY single non-empty image failed so retry can recover transient storage blips.
        if (uploaded.Count == 0 && lastError is not null)
        {
            throw lastError;
        }

        return uploaded;

        async Task<UploadedYardEventImage?> UploadSingleAsync(
            IImageStorage storage,
            ImageInput imgInput,
            Guid cId,
            Guid sId,
            string vId,
            Guid evId,
            string cNo,
            CancellationToken token)
        {
            try
            {
                var stored = await storage.UploadAsync(
                    new ImageUpload(
                        imgInput.Image,
                        cId,
                        sId,
                        vId,
                        evId,
                        cNo,
                        imgInput.ImageType,
                        imgInput.CameraId,
                        imgInput.CapturedAt),
                    token);
                return new UploadedYardEventImage(imgInput, stored);
            }
            catch (Exception ex)
            {
                lastError = ex;
                return null;
            }
        }
    }

    public static List<string> ApplyUploadedImages(
        IYardOpsDbContext db,
        YardEvent ev,
        IReadOnlyList<UploadedYardEventImage> uploadedImages)
    {
        var replacedStorageKeys = new List<string>();
        var preExistingImages = ev.Images.ToList();
        var updatedPreExisting = new HashSet<YardEventImage>();

        foreach (var item in uploadedImages)
        {
            var existingImg = preExistingImages.FirstOrDefault(img =>
                !updatedPreExisting.Contains(img) &&
                string.Equals(img.ImageType, item.Input.ImageType, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(img.CameraId, item.Input.CameraId, StringComparison.OrdinalIgnoreCase));

            if (existingImg is not null)
            {
                updatedPreExisting.Add(existingImg);
                if (!string.IsNullOrWhiteSpace(existingImg.StorageKey) &&
                    !string.Equals(existingImg.StorageKey, item.Stored.StorageKey, StringComparison.Ordinal))
                {
                    replacedStorageKeys.Add(existingImg.StorageKey);
                }

                existingImg.CapturedAt = item.Input.CapturedAt;
                existingImg.StorageKey = item.Stored.StorageKey;
                existingImg.Url = item.Stored.Url;
                existingImg.ContentType = item.Stored.ContentType;
                existingImg.SizeBytes = item.Stored.SizeBytes;
            }
            else
            {
                var newImg = new YardEventImage
                {
                    YardEventId = ev.Id,
                    ImageType = item.Input.ImageType,
                    CameraId = item.Input.CameraId,
                    CapturedAt = item.Input.CapturedAt,
                    StorageKey = item.Stored.StorageKey,
                    Url = item.Stored.Url,
                    ContentType = item.Stored.ContentType,
                    SizeBytes = item.Stored.SizeBytes
                };
                db.YardEventImages.Add(newImg);
                if (!ev.Images.Contains(newImg))
                {
                    ev.Images.Add(newImg);
                }
            }
        }

        return replacedStorageKeys;
    }

    public static async Task DeleteStorageKeysBestEffortAsync(
        IImageStorage imageStorage,
        IEnumerable<string> storageKeys)
    {
        foreach (var key in storageKeys)
        {
            if (string.IsNullOrWhiteSpace(key))
            {
                continue;
            }

            try
            {
                await imageStorage.DeleteAsync(key, CancellationToken.None);
            }
            catch
            {
                // Best-effort cleanup only; callers must preserve the primary outcome or exception.
            }
        }
    }
}
