using MComic.Application.Contracts;

namespace MComic.Application.Abstractions.Storage;

/// <summary>
/// Defines cache inspection and cleanup operations that remain strictly separated from
/// permanent offline comic library content.
/// </summary>
public interface ICacheManagementService
{
    /// <summary>
    /// Enumerates all disposable cache files currently stored in the cache directories.
    /// </summary>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A read-only list of cached file descriptors.</returns>
    Task<IReadOnlyList<CacheEntryInfo>> GetCacheEntriesAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Calculates the total storage size in bytes currently consumed by disposable cache files.
    /// </summary>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>The total cache usage in bytes.</returns>
    Task<long> GetCacheSizeBytesAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Deletes disposable cache entries older than the specified maximum age while skipping active resources.
    /// </summary>
    /// <param name="maxAge">The maximum age an entry may have before it is considered expired.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A summary of the cleanup operation.</returns>
    Task<CacheCleanupResult> RemoveExpiredEntriesAsync(TimeSpan maxAge, CancellationToken cancellationToken);

    /// <summary>
    /// Evicts the oldest non-active disposable cache entries until total cache usage is at or below the specified limit.
    /// </summary>
    /// <param name="maxSizeBytes">The maximum allowed cache size in bytes.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A summary of the cleanup operation.</returns>
    Task<CacheCleanupResult> EnforceSizeLimitAsync(long maxSizeBytes, CancellationToken cancellationToken);

    /// <summary>
    /// Deletes orphaned temporary files that are not associated with any active download or storage operation.
    /// </summary>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A summary of the cleanup operation.</returns>
    Task<CacheCleanupResult> CleanupOrphanedTemporaryFilesAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Deletes all non-active disposable cache files without touching permanent downloaded comics or the database.
    /// </summary>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A summary of the cleanup operation.</returns>
    Task<CacheCleanupResult> ClearCacheAsync(CancellationToken cancellationToken);
}
