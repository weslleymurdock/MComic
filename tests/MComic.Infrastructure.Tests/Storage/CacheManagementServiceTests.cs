using MComic.Application.Abstractions.Storage;
using MComic.Application.Contracts;
using MComic.Application.Exceptions;
using MComic.Domain.Enums;
using MComic.Domain.ValueObjects;
using MComic.Infrastructure.Storage;
using MComic.Infrastructure.Tests.TestHelpers;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace MComic.Infrastructure.Tests.Storage;

/// <summary>
/// Verifies <see cref="FileSystemCacheManagementService"/> enumeration, size calculation,
/// expiration cleanup, size-limit eviction, active-resource safety, and preservation of permanent library files.
/// </summary>
public sealed class CacheManagementServiceTests
{
    /// <summary>
    /// Fixed reference timestamp for deterministic cache expiration tests.
    /// </summary>
    private static readonly DateTimeOffset Now = new(2026, 9, 1, 12, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// Verifies cache enumeration and size calculation cover only disposable cache directories
    /// and exclude permanent library comics, covers, and the SQLite database.
    /// </summary>
    [Fact]
    public async Task EnumerationAndSizeCalculation_ExcludesPermanentLibraryAndDatabase()
    {
        using var scope = new TempStorageTestScope();
        var clock = new FakeDateTimeProvider(Now);
        await using var provider = scope.BuildServiceProvider(clock);

        var resolver = provider.GetRequiredService<IStorageDirectoryResolver>();
        var localStorage = provider.GetRequiredService<ILocalComicStorage>();
        var cacheManager = provider.GetRequiredService<ICacheManagementService>();
        var ct = TestContext.Current.CancellationToken;

        // Create permanent library comic + cover + database file.
        await using (var stream = new MemoryStream(new byte[500]))
        {
            await localStorage.SaveContentAsync(
                ComicId.Create("perm-comic"),
                new ComicFileInfo("perm.cbz", ComicFormat.Cbz, 500),
                stream,
                ct);
        }

        resolver.EnsureDirectoryExists(resolver.CoversDirectory);
        await File.WriteAllBytesAsync(Path.Combine(resolver.CoversDirectory, "cover.jpg"), new byte[300], ct);
        resolver.EnsureDirectoryExists(resolver.DatabaseDirectory);
        await File.WriteAllBytesAsync(resolver.DatabaseFilePath, new byte[400], ct);

        // Create disposable cache files.
        resolver.EnsureDirectoryExists(resolver.CachePagesDirectory);
        resolver.EnsureDirectoryExists(resolver.CacheThumbnailsDirectory);
        await File.WriteAllBytesAsync(Path.Combine(resolver.CachePagesDirectory, "page-1.jpg"), new byte[100], ct);
        await File.WriteAllBytesAsync(Path.Combine(resolver.CacheThumbnailsDirectory, "thumb-1.jpg"), new byte[250], ct);

        var entries = await cacheManager.GetCacheEntriesAsync(ct);
        Assert.Equal(2, entries.Count);
        Assert.Contains(entries, e => e.Category == CacheCategory.Pages && e.SizeBytes == 100);
        Assert.Contains(entries, e => e.Category == CacheCategory.Thumbnails && e.SizeBytes == 250);
        Assert.Equal(350, await cacheManager.GetCacheSizeBytesAsync(ct));
    }

    /// <summary>
    /// Verifies that expired entries are removed while fresh entries and permanent library content remain intact.
    /// </summary>
    [Fact]
    public async Task RemoveExpiredEntriesAsync_RemovesOnlyExpiredCacheFiles()
    {
        using var scope = new TempStorageTestScope();
        var clock = new FakeDateTimeProvider(Now);
        await using var provider = scope.BuildServiceProvider(clock);

        var resolver = provider.GetRequiredService<IStorageDirectoryResolver>();
        var cacheManager = provider.GetRequiredService<ICacheManagementService>();
        var ct = TestContext.Current.CancellationToken;

        resolver.EnsureDirectoryExists(resolver.CachePagesDirectory);
        var expiredFile = Path.Combine(resolver.CachePagesDirectory, "old-page.jpg");
        var freshFile = Path.Combine(resolver.CachePagesDirectory, "fresh-page.jpg");

        await File.WriteAllBytesAsync(expiredFile, new byte[120], ct);
        await File.WriteAllBytesAsync(freshFile, new byte[80], ct);

        File.SetLastWriteTimeUtc(expiredFile, Now.AddDays(-10).UtcDateTime);
        File.SetLastWriteTimeUtc(freshFile, Now.AddHours(-2).UtcDateTime);

        var result = await cacheManager.RemoveExpiredEntriesAsync(TimeSpan.FromDays(7), ct);

        Assert.Equal(1, result.FilesDeleted);
        Assert.Equal(120, result.BytesFreed);
        Assert.Equal(0, result.SkippedActiveFiles);
        Assert.False(File.Exists(expiredFile));
        Assert.True(File.Exists(freshFile));

        await Assert.ThrowsAsync<ValidationException>(() =>
            cacheManager.RemoveExpiredEntriesAsync(TimeSpan.FromSeconds(-1), ct));
    }

    /// <summary>
    /// Verifies that enforcing a cache size limit evicts the oldest files first until usage is within bounds.
    /// </summary>
    [Fact]
    public async Task EnforceSizeLimitAsync_EvictsOldestEntriesFirst()
    {
        using var scope = new TempStorageTestScope();
        var clock = new FakeDateTimeProvider(Now);
        await using var provider = scope.BuildServiceProvider(clock);

        var resolver = provider.GetRequiredService<IStorageDirectoryResolver>();
        var cacheManager = provider.GetRequiredService<ICacheManagementService>();
        var ct = TestContext.Current.CancellationToken;

        resolver.EnsureDirectoryExists(resolver.CachePagesDirectory);
        var oldest = Path.Combine(resolver.CachePagesDirectory, "oldest.jpg");
        var middle = Path.Combine(resolver.CachePagesDirectory, "middle.jpg");
        var newest = Path.Combine(resolver.CachePagesDirectory, "newest.jpg");

        await File.WriteAllBytesAsync(oldest, new byte[100], ct);
        await File.WriteAllBytesAsync(middle, new byte[100], ct);
        await File.WriteAllBytesAsync(newest, new byte[100], ct);

        File.SetLastWriteTimeUtc(oldest, Now.AddHours(-3).UtcDateTime);
        File.SetLastWriteTimeUtc(middle, Now.AddHours(-2).UtcDateTime);
        File.SetLastWriteTimeUtc(newest, Now.AddHours(-1).UtcDateTime);

        var result = await cacheManager.EnforceSizeLimitAsync(maxSizeBytes: 150, ct);

        Assert.Equal(2, result.FilesDeleted);
        Assert.Equal(200, result.BytesFreed);
        Assert.False(File.Exists(oldest));
        Assert.False(File.Exists(middle));
        Assert.True(File.Exists(newest));
        Assert.Equal(100, await cacheManager.GetCacheSizeBytesAsync(ct));
    }

    /// <summary>
    /// Verifies that active files tracked by <see cref="IActiveStorageResourceTracker"/> are skipped
    /// during cache and temporary-file cleanup, and that permanent comics are never deleted by <see cref="ICacheManagementService.ClearCacheAsync"/>.
    /// </summary>
    [Fact]
    public async Task Cleanup_RespectsActiveResourcesAndPreservesPermanentLibrary()
    {
        using var scope = new TempStorageTestScope();
        var clock = new FakeDateTimeProvider(Now);
        await using var provider = scope.BuildServiceProvider(clock);

        var resolver = provider.GetRequiredService<IStorageDirectoryResolver>();
        var tracker = provider.GetRequiredService<IActiveStorageResourceTracker>();
        var localStorage = provider.GetRequiredService<ILocalComicStorage>();
        var cacheManager = provider.GetRequiredService<ICacheManagementService>();
        var ct = TestContext.Current.CancellationToken;

        // Save permanent comic.
        var permanentId = ComicId.Create("permanent-1");
        await using (var stream = new MemoryStream("permanent-comic-bytes"u8.ToArray()))
        {
            await localStorage.SaveContentAsync(
                permanentId,
                new ComicFileInfo("permanent.cbz", ComicFormat.Cbz, 21),
                stream,
                ct);
        }

        // Create active and inactive temporary files.
        resolver.EnsureDirectoryExists(resolver.TemporaryDirectory);
        var activeTemp = Path.Combine(resolver.TemporaryDirectory, "active.download.tmp");
        var orphanTemp = Path.Combine(resolver.TemporaryDirectory, "orphan.download.tmp");
        await File.WriteAllBytesAsync(activeTemp, new byte[50], ct);
        await File.WriteAllBytesAsync(orphanTemp, new byte[75], ct);

        // Create active and inactive cache files.
        resolver.EnsureDirectoryExists(resolver.CacheThumbnailsDirectory);
        var activeThumb = Path.Combine(resolver.CacheThumbnailsDirectory, "active-thumb.jpg");
        var idleThumb = Path.Combine(resolver.CacheThumbnailsDirectory, "idle-thumb.jpg");
        await File.WriteAllBytesAsync(activeThumb, new byte[60], ct);
        await File.WriteAllBytesAsync(idleThumb, new byte[90], ct);

        using (tracker.Acquire(activeTemp))
        using (tracker.Acquire(activeThumb))
        {
            var tempResult = await cacheManager.CleanupOrphanedTemporaryFilesAsync(ct);
            Assert.Equal(1, tempResult.FilesDeleted);
            Assert.Equal(75, tempResult.BytesFreed);
            Assert.Equal(1, tempResult.SkippedActiveFiles);
            Assert.True(File.Exists(activeTemp));
            Assert.False(File.Exists(orphanTemp));

            var clearResult = await cacheManager.ClearCacheAsync(ct);
            Assert.Equal(1, clearResult.FilesDeleted);
            Assert.Equal(90, clearResult.BytesFreed);
            Assert.Equal(1, clearResult.SkippedActiveFiles);
            Assert.True(File.Exists(activeThumb));
            Assert.False(File.Exists(idleThumb));
        }

        // Once leases are disposed, both active files can now be cleaned up.
        var postTempResult = await cacheManager.CleanupOrphanedTemporaryFilesAsync(ct);
        Assert.Equal(1, postTempResult.FilesDeleted);
        Assert.False(File.Exists(activeTemp));

        var postClearResult = await cacheManager.ClearCacheAsync(ct);
        Assert.Equal(1, postClearResult.FilesDeleted);
        Assert.False(File.Exists(activeThumb));

        // Permanent downloaded comic must remain completely untouched.
        Assert.True(await localStorage.ExistsAsync(permanentId, ct));
    }

    /// <summary>
    /// Verifies that cache management operations honor cancellation tokens immediately.
    /// </summary>
    [Fact]
    public async Task CacheOperations_HonorCancellationToken()
    {
        using var scope = new TempStorageTestScope();
        await using var provider = scope.BuildServiceProvider();
        var cacheManager = provider.GetRequiredService<ICacheManagementService>();

        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cacheManager.GetCacheEntriesAsync(cts.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cacheManager.GetCacheSizeBytesAsync(cts.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cacheManager.RemoveExpiredEntriesAsync(TimeSpan.Zero, cts.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cacheManager.EnforceSizeLimitAsync(0, cts.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cacheManager.CleanupOrphanedTemporaryFilesAsync(cts.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cacheManager.ClearCacheAsync(cts.Token));
    }
}
