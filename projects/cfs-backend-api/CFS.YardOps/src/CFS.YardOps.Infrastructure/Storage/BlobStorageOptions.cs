namespace CFS.YardOps.Infrastructure.Storage;

public sealed class BlobStorageOptions
{
    public const string Section = "BlobStorage";

    public string ConnectionString { get; set; } = string.Empty;
    public string ContainerName { get; set; } = "prosperimages";
    public string Folder { get; set; } = "YardOps";
    public long MaxImageBytes { get; set; } = 10 * 1024 * 1024;
    /// <summary>Disabled by default so Azure Blob stores the exact original camera pixels for crisp zoom clarity.</summary>
    public bool EnableCompression { get; set; } = false;
    /// <summary>0 = preserve original pixel resolution so zoomed container/seal numbers stay sharp.</summary>
    public int MaxCompressionDimension { get; set; } = 0;
    /// <summary>High quality WebP (90) keeps text and digits sharp when zoomed in.</summary>
    public int WebpQuality { get; set; } = 90;
    /// <summary>Skip re-encoding already compact images under 250 KB to avoid unnecessary quality loss.</summary>
    public int MinBytesToCompress { get; set; } = 250 * 1024;
    public string BlobCacheControl { get; set; } = "public, max-age=31536000, immutable";
}