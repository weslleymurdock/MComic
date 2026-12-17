namespace MComic.Infrastructure.Storage;

/// <summary>
/// Configures local comic file storage and cache management defaults.
/// </summary>
public sealed class LocalStorageOptions
{
    /// <summary>
    /// Gets or sets the streaming copy buffer size in bytes used when persisting comic files.
    /// </summary>
    public int CopyBufferSize { get; set; } = 81920;

    /// <summary>
    /// Gets or sets the default maximum cache size in bytes when enforcing cache limits.
    /// </summary>
    public long DefaultMaxCacheSizeBytes { get; set; } = 256L * 1024 * 1024;

    /// <summary>
    /// Gets or sets the default cache entry expiration window.
    /// </summary>
    public TimeSpan DefaultCacheExpiration { get; set; } = TimeSpan.FromDays(7);
}
