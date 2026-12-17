using MComic.Application.Abstractions.Common;
using MComic.Application.Abstractions.Storage;
using MComic.Application.Contracts;
using MComic.Application.Exceptions;
using Microsoft.Extensions.Logging;

namespace MComic.Infrastructure.Storage;

/// <summary>
/// Implements <see cref="ICacheManagementService"/> for disposable cache directories
/// (<c>Cache/Pages</c>, <c>Cache/Thumbnails</c>) and orphaned temporary staging files (<c>Temporary</c>)
/// without touching permanent offline comic library content or the SQLite database.
/// </summary>
/// <param name="directoryResolver">The storage directory resolver.</param>
/// <param name="activeResourceTracker">The tracker identifying actively used files that must not be deleted.</param>
/// <param name="dateTimeProvider">The clock provider used for cache expiration calculations.</param>
/// <param name="logger">The logger used for cache cleanup diagnostics.</param>
public sealed class FileSystemCacheManagementService(
    IStorageDirectoryResolver directoryResolver,
    IActiveStorageResourceTracker activeResourceTracker,
    IDateTimeProvider dateTimeProvider,
    ILogger<FileSystemCacheManagementService> logger) : ICacheManagementService
{
    /// <inheritdoc />
    public Task<IReadOnlyList<CacheEntryInfo>> GetCacheEntriesAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var entries = EnumerateDisposableCacheEntries(cancellationToken)
            .Select(item => item.Entry)
            .ToList()
            .AsReadOnly();

        return Task.FromResult<IReadOnlyList<CacheEntryInfo>>(entries);
    }

    /// <inheritdoc />
    public Task<long> GetCacheSizeBytesAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        long totalBytes = 0;
        foreach (var item in EnumerateDisposableCacheEntries(cancellationToken))
        {
            totalBytes += item.Entry.SizeBytes;
        }

        return Task.FromResult(totalBytes);
    }

    /// <inheritdoc />
    public Task<CacheCleanupResult> RemoveExpiredEntriesAsync(TimeSpan maxAge, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (maxAge < TimeSpan.Zero)
        {
            throw new ValidationException("Cache expiration maxAge cannot be negative.");
        }

        var cutoffUtc = dateTimeProvider.UtcNow - maxAge;
        var candidates = EnumerateDisposableCacheEntries(cancellationToken)
            .Where(item => item.Entry.LastModifiedUtc < cutoffUtc)
            .ToList();

        return Task.FromResult(DeleteCandidates(candidates, cancellationToken));
    }

    /// <inheritdoc />
    public Task<CacheCleanupResult> EnforceSizeLimitAsync(long maxSizeBytes, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (maxSizeBytes < 0)
        {
            throw new ValidationException("Cache maxSizeBytes cannot be negative.");
        }

        var entries = EnumerateDisposableCacheEntries(cancellationToken)
            .OrderBy(item => item.Entry.LastModifiedUtc)
            .ThenBy(item => item.FullPath, StringComparer.Ordinal)
            .ToList();

        long currentSize = entries.Sum(item => item.Entry.SizeBytes);
        if (currentSize <= maxSizeBytes)
        {
            return Task.FromResult(new CacheCleanupResult(0, 0, 0));
        }

        var filesDeleted = 0;
        long bytesFreed = 0;
        var skippedActive = 0;

        foreach (var candidate in entries)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (currentSize <= maxSizeBytes)
            {
                break;
            }

            if (activeResourceTracker.IsActive(candidate.FullPath))
            {
                skippedActive++;
                continue;
            }

            if (TryDeleteCacheFile(candidate.FullPath))
            {
                filesDeleted++;
                bytesFreed += candidate.Entry.SizeBytes;
                currentSize -= candidate.Entry.SizeBytes;
            }
        }

        return Task.FromResult(new CacheCleanupResult(filesDeleted, bytesFreed, skippedActive));
    }

    /// <inheritdoc />
    public Task<CacheCleanupResult> CleanupOrphanedTemporaryFilesAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var candidates = EnumerateDirectoryEntries(
            directoryResolver.TemporaryDirectory,
            CacheCategory.Temporary,
            "Temporary",
            cancellationToken);

        return Task.FromResult(DeleteCandidates(candidates, cancellationToken));
    }

    /// <inheritdoc />
    public Task<CacheCleanupResult> ClearCacheAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var candidates = EnumerateDisposableCacheEntries(cancellationToken);
        return Task.FromResult(DeleteCandidates(candidates, cancellationToken));
    }

    /// <summary>
    /// Enumerates all files stored under the disposable <c>Cache/Pages</c> and <c>Cache/Thumbnails</c> directories.
    /// </summary>
    /// <param name="cancellationToken">The token used to cancel enumeration.</param>
    /// <returns>A list of cache file descriptors paired with their full paths.</returns>
    private List<TrackedCacheFile> EnumerateDisposableCacheEntries(CancellationToken cancellationToken)
    {
        var results = new List<TrackedCacheFile>();
        results.AddRange(EnumerateDirectoryEntries(
            directoryResolver.CachePagesDirectory,
            CacheCategory.Pages,
            "Cache/Pages",
            cancellationToken));
        results.AddRange(EnumerateDirectoryEntries(
            directoryResolver.CacheThumbnailsDirectory,
            CacheCategory.Thumbnails,
            "Cache/Thumbnails",
            cancellationToken));

        return results;
    }

    /// <summary>
    /// Enumerates all files recursively inside a specific cache or temporary directory.
    /// </summary>
    /// <param name="directoryPath">The absolute directory path to enumerate.</param>
    /// <param name="category">The logical cache category.</param>
    /// <param name="relativePrefix">The logical relative prefix for reporting.</param>
    /// <param name="cancellationToken">The token used to cancel enumeration.</param>
    /// <returns>A list of discovered files in the directory.</returns>
    private static List<TrackedCacheFile> EnumerateDirectoryEntries(
        string directoryPath,
        CacheCategory category,
        string relativePrefix,
        CancellationToken cancellationToken)
    {
        var results = new List<TrackedCacheFile>();
        if (!Directory.Exists(directoryPath))
        {
            return results;
        }

        foreach (var filePath in Directory.EnumerateFiles(directoryPath, "*", SearchOption.AllDirectories))
        {
            cancellationToken.ThrowIfCancellationRequested();

            var info = new FileInfo(filePath);
            if (!info.Exists)
            {
                continue;
            }

            var relativeWithinDir = Path.GetRelativePath(directoryPath, filePath).Replace('\\', '/');
            var relativePath = $"{relativePrefix}/{relativeWithinDir}";
            var entry = new CacheEntryInfo(
                RelativePath: relativePath,
                Category: category,
                SizeBytes: info.Length,
                LastModifiedUtc: new DateTimeOffset(info.LastWriteTimeUtc, TimeSpan.Zero));

            results.Add(new TrackedCacheFile(filePath, entry));
        }

        return results;
    }

    /// <summary>
    /// Deletes all non-active candidate files and returns a summary of the cleanup operation.
    /// </summary>
    /// <param name="candidates">The candidate files to remove.</param>
    /// <param name="cancellationToken">The token used to cancel deletion.</param>
    /// <returns>A <see cref="CacheCleanupResult"/> summarizing deleted and skipped files.</returns>
    private CacheCleanupResult DeleteCandidates(
        IReadOnlyList<TrackedCacheFile> candidates,
        CancellationToken cancellationToken)
    {
        var filesDeleted = 0;
        long bytesFreed = 0;
        var skippedActive = 0;

        foreach (var candidate in candidates)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (activeResourceTracker.IsActive(candidate.FullPath))
            {
                skippedActive++;
                continue;
            }

            if (TryDeleteCacheFile(candidate.FullPath))
            {
                filesDeleted++;
                bytesFreed += candidate.Entry.SizeBytes;
            }
        }

        return new CacheCleanupResult(filesDeleted, bytesFreed, skippedActive);
    }

    /// <summary>
    /// Attempts to delete a single disposable cache or temporary file, logging and skipping locked files.
    /// </summary>
    /// <param name="filePath">The absolute path of the file to delete.</param>
    /// <returns><see langword="true"/> if the file was deleted; otherwise, <see langword="false"/>.</returns>
    private bool TryDeleteCacheFile(string filePath)
    {
        try
        {
            if (!File.Exists(filePath))
            {
                return false;
            }

            File.Delete(filePath);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Skipped deleting cache file '{FilePath}' due to I/O restriction.", filePath);
            return false;
        }
    }

    /// <summary>
    /// Pairs a resolved absolute file path with its public <see cref="CacheEntryInfo"/> descriptor.
    /// </summary>
    /// <param name="FullPath">The absolute file path on disk.</param>
    /// <param name="Entry">The public cache entry descriptor.</param>
    private sealed record TrackedCacheFile(string FullPath, CacheEntryInfo Entry);
}
