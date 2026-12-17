using MComic.Application.Abstractions.Storage;
using MComic.Reader.Exceptions;
using MComic.Reader.Sessions;
using MComic.Reader.Tests.TestHelpers;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace MComic.Reader.Tests.Sessions;

/// <summary>
/// Integration tests verifying session lifecycle, idempotent disposal, cancellation, concurrent page loads,
/// independent sessions, Windows file-lock release, and Stage 3 cache cleanup coordination.
/// </summary>
public sealed class ReaderLifecycleAndCacheTests
{
    /// <summary>
    /// Verifies that disposing a session is idempotent, rejects subsequent operations, and releases file locks on Windows.
    /// </summary>
    [Fact]
    public async Task DisposeAsync_IsIdempotentRejectsClosedOpsAndReleasesFileLocks()
    {
        using var scope = new ReaderTempTestScope();
        var cbzPath = Path.Combine(scope.WorkspaceDirectory, "lock-test.cbz");
        ReaderTestFixtures.CreateZipFile(cbzPath,
        [
            ("1.png", ReaderTestFixtures.CreateValidPngBytes(300, 400)),
        ]);

        await using var provider = scope.BuildServiceProvider(configureReader: o => o.PrefetchAheadCount = 0);
        var readerService = provider.GetRequiredService<IComicReaderService>();

        var session = await readerService.OpenLocalCbzAsync(cbzPath, cancellationToken: CancellationToken.None);
        await session.DisposeAsync();
        await session.DisposeAsync(); // Repeated disposal must be safe and idempotent.

        Assert.True(session.IsClosed);
        Assert.Throws<ReaderSessionClosedException>(() => session.GetCurrentPage());
        await Assert.ThrowsAsync<ReaderSessionClosedException>(
            () => session.LoadPageAsync(0, CancellationToken.None));
        await Assert.ThrowsAsync<ReaderSessionClosedException>(
            () => session.MoveNextAsync(CancellationToken.None));

        // On Windows, deleting the archive succeeds only if the FileStream was properly closed.
        File.Delete(cbzPath);
        Assert.False(File.Exists(cbzPath));
    }

    /// <summary>
    /// Verifies that cancellation during open and during page load does not leak file handles.
    /// </summary>
    [Fact]
    public async Task Cancellation_DuringOpenAndPageLoad_DoesNotLeakResources()
    {
        using var scope = new ReaderTempTestScope();
        var cbzPath = Path.Combine(scope.WorkspaceDirectory, "cancel-test.cbz");
        ReaderTestFixtures.CreateZipFile(cbzPath,
        [
            ("1.png", ReaderTestFixtures.CreateValidPngBytes(200, 300)),
        ]);

        await using var provider = scope.BuildServiceProvider(configureReader: o => o.PrefetchAheadCount = 0);
        var readerService = provider.GetRequiredService<IComicReaderService>();

        using var cancelledCts = new CancellationTokenSource();
        await cancelledCts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => readerService.OpenLocalCbzAsync(cbzPath, cancellationToken: cancelledCts.Token));

        await using (var session = await readerService.OpenLocalCbzAsync(cbzPath, cancellationToken: CancellationToken.None))
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => session.LoadPageAsync(0, cancelledCts.Token));
        }

        File.Delete(cbzPath);
        Assert.False(File.Exists(cbzPath));
    }

    /// <summary>
    /// Verifies that a failed page load (corrupt image entry) does not lock or break subsequent valid page loads.
    /// </summary>
    [Fact]
    public async Task LoadPageAsync_CorruptImageEntry_DoesNotBreakSessionForValidPages()
    {
        using var scope = new ReaderTempTestScope();
        var cbzPath = Path.Combine(scope.WorkspaceDirectory, "mixed-valid-invalid.cbz");
        ReaderTestFixtures.CreateZipFile(cbzPath,
        [
            ("1.jpg", [0xDE, 0xAD, 0xBE, 0xEF]),
            ("2.png", ReaderTestFixtures.CreateValidPngBytes(500, 700)),
        ]);

        await using var provider = scope.BuildServiceProvider(configureReader: o => o.PrefetchAheadCount = 0);
        var readerService = provider.GetRequiredService<IComicReaderService>();

        await using var session = await readerService.OpenLocalCbzAsync(cbzPath, cancellationToken: CancellationToken.None);

        await Assert.ThrowsAsync<InvalidComicImageException>(
            () => session.LoadPageAsync(0, CancellationToken.None));

        await using var validPage = await session.LoadPageAsync(1, CancellationToken.None);
        Assert.Equal(500, validPage.Metadata.Width);
        Assert.Equal(700, validPage.Metadata.Height);
    }

    /// <summary>
    /// Verifies that concurrent page loads on the same CBZ session execute safely without corrupting shared archive state.
    /// </summary>
    [Fact]
    public async Task LoadPageAsync_ConcurrentRequests_ReturnsValidMetadataForEveryPage()
    {
        using var scope = new ReaderTempTestScope();
        var cbzPath = Path.Combine(scope.WorkspaceDirectory, "concurrent.cbz");
        var entries = Enumerable.Range(1, 12)
            .Select(i => ($"{i:D2}.png", ReaderTestFixtures.CreateValidPngBytes(100 + i, 200 + i)))
            .ToArray();
        ReaderTestFixtures.CreateZipFile(cbzPath, entries);

        await using var provider = scope.BuildServiceProvider(configureReader: o => o.PrefetchAheadCount = 0);
        var readerService = provider.GetRequiredService<IComicReaderService>();

        await using var session = await readerService.OpenLocalCbzAsync(cbzPath, cancellationToken: CancellationToken.None);

        var tasks = Enumerable.Range(0, 12)
            .Select(async index =>
            {
                await using var content = await session.LoadPageAsync(index, CancellationToken.None);
                return (index, content.Metadata.Width, content.Metadata.Height);
            });

        var results = await Task.WhenAll(tasks);

        foreach (var (index, width, height) in results)
        {
            Assert.Equal(101 + index, width);
            Assert.Equal(201 + index, height);
        }
    }

    /// <summary>
    /// Verifies that multiple independent sessions opened against the same archive do not interfere with one another on disposal.
    /// </summary>
    [Fact]
    public async Task MultipleIndependentSessions_DisposingOneDoesNotInvalidateAnother()
    {
        using var scope = new ReaderTempTestScope();
        var cbzPath = Path.Combine(scope.WorkspaceDirectory, "shared.cbz");
        ReaderTestFixtures.CreateZipFile(cbzPath,
        [
            ("1.png", ReaderTestFixtures.CreateValidPngBytes(400, 600)),
            ("2.png", ReaderTestFixtures.CreateValidPngBytes(410, 610)),
        ]);

        await using var provider = scope.BuildServiceProvider(configureReader: o => o.PrefetchAheadCount = 0);
        var readerService = provider.GetRequiredService<IComicReaderService>();

        var session1 = await readerService.OpenLocalCbzAsync(cbzPath, cancellationToken: CancellationToken.None);
        await using var session2 = await readerService.OpenLocalCbzAsync(cbzPath, cancellationToken: CancellationToken.None);

        await session1.DisposeAsync();
        Assert.True(session1.IsClosed);
        Assert.False(session2.IsClosed);

        await using var page = await session2.LoadPageAsync(1, CancellationToken.None);
        Assert.Equal(410, page.Metadata.Width);
    }

    /// <summary>
    /// Verifies that active cached page streams are protected by <see cref="IStorageResourceLeaseTracker"/>
    /// during <see cref="ICacheManagementService.ClearCacheAsync"/> and become evictable after disposal.
    /// </summary>
    [Fact]
    public async Task CacheIntegration_ActivePageLeasePreventsDeletionUntilDisposed()
    {
        using var scope = new ReaderTempTestScope();
        var cbzPath = Path.Combine(scope.WorkspaceDirectory, "cache-lease.cbz");
        ReaderTestFixtures.CreateZipFile(cbzPath,
        [
            ("1.png", ReaderTestFixtures.CreateValidPngBytes(320, 480)),
        ]);

        await using var provider = scope.BuildServiceProvider(
            configureReader: o =>
            {
                o.UseDiskPageCache = true;
                o.PrefetchAheadCount = 0;
            });

        var readerService = provider.GetRequiredService<IComicReaderService>();
        var cacheManager = provider.GetRequiredService<ICacheManagementService>();

        await using var session = await readerService.OpenLocalCbzAsync(cbzPath, cancellationToken: CancellationToken.None);

        var activePage = await session.LoadPageAsync(0, CancellationToken.None);
        try
        {
            var duringUseCleanup = await cacheManager.ClearCacheAsync(CancellationToken.None);
            Assert.True(duringUseCleanup.SkippedActiveFiles >= 1);
            Assert.Equal(0, duringUseCleanup.FilesDeleted);
        }
        finally
        {
            await activePage.DisposeAsync();
        }

        var afterDisposeCleanup = await cacheManager.ClearCacheAsync(CancellationToken.None);
        Assert.True(afterDisposeCleanup.FilesDeleted >= 1);
        Assert.Equal(0, afterDisposeCleanup.SkippedActiveFiles);
    }
}
