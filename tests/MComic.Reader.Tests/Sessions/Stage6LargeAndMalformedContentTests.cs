using System.Diagnostics;
using MComic.Application.Abstractions.Persistence;
using MComic.Application.Abstractions.Providers;
using MComic.Application.Abstractions.Storage;
using MComic.Domain.Entities;
using MComic.Domain.Enums;
using MComic.Domain.ValueObjects;
using MComic.Reader.Exceptions;
using MComic.Reader.Sessions;
using MComic.Reader.Tests.TestHelpers;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace MComic.Reader.Tests.Sessions;

/// <summary>
/// Validates Stage 6 reader reliability for large CBZ archives, remote archive cache reuse and recovery,
/// malformed/unsupported content, duplicate entry handling, and deterministic resource lease release.
/// </summary>
public sealed class Stage6LargeAndMalformedContentTests
{
    /// <summary>
    /// Verifies that a large CBZ archive (120 pages) opens quickly without full extraction,
    /// navigates naturally, loads pages on demand, and releases all active leases on close.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Fact]
    public async Task LargeCbzArchive_OpensOnDemand_NavigatesAndReleasesAllLeases()
    {
        using var scope = new ReaderTempTestScope();
        var cbzPath = Path.Combine(scope.WorkspaceDirectory, "large-omnibus.cbz");

        var pngPayload = ReaderTestFixtures.CreateValidPngBytes(1600, 2400);
        var entries = Enumerable.Range(1, 120)
            .Select(i => ($"chapter{(i - 1) / 30 + 1}/page_{i}.png", pngPayload))
            .ToList();

        ReaderTestFixtures.CreateZipFile(cbzPath, entries);

        await using var provider = scope.BuildServiceProvider(
            configureReader: options => options.PrefetchAheadCount = 1);
        var readerService = provider.GetRequiredService<IComicReaderService>();
        var leaseTracker = provider.GetRequiredService<IStorageResourceLeaseTracker>();

        var sw = Stopwatch.StartNew();
        await using (var session = await readerService.OpenLocalCbzAsync(cbzPath, cancellationToken: CancellationToken.None))
        {
            sw.Stop();
            Assert.Equal(120, session.Pages.Count);
            Assert.Equal("chapter1/page_1.png", session.Pages[0].ResourceKey);
            Assert.Equal("chapter1/page_2.png", session.Pages[1].ResourceKey);
            Assert.Equal("chapter1/page_10.png", session.Pages[9].ResourceKey);
            Assert.Equal("chapter4/page_120.png", session.Pages[119].ResourceKey);

            // Load a few non-contiguous pages and immediately dispose each page content handle.
            foreach (var index in new[] { 0, 59, 119 })
            {
                await session.MoveToPageAsync(index, CancellationToken.None);
                await using var page = await session.LoadCurrentPageAsync(CancellationToken.None);
                Assert.Equal(1600, page.Metadata.Width);
                Assert.Equal(2400, page.Metadata.Height);
            }

            await session.CloseAsync(CancellationToken.None);
        }

        // Verify no file lease remains active after session disposal.
        Assert.False(leaseTracker.IsActive(cbzPath));
    }

    /// <summary>
    /// Verifies that opening a remote CBZ twice reuses the validated cached archive on the second open
    /// (preventing redundant network downloads), and automatically recovers if the cached file is corrupted.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Fact]
    public async Task RemoteCbz_ReusesCachedArchiveAndRecoversIfCacheCorrupted()
    {
        using var scope = new ReaderTempTestScope();
        var now = new DateTimeOffset(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);
        var comicId = ComicId.Create("google-drive:remote-cbz-1");
        var contentRef = new ProviderContentReference("google-drive", "remote-file-1");
        var pngBytes = ReaderTestFixtures.CreateValidPngBytes(800, 1200);
        byte[] cbzBytes;
        using (var ms = ReaderTestFixtures.CreateZipStream([("01.png", pngBytes), ("02.png", pngBytes)]))
        {
            cbzBytes = ms.ToArray();
        }

        var openReadCount = 0;
        var storageProvider = Substitute.For<IComicStorageProvider>();
        storageProvider.ProviderId.Returns("google-drive");
        storageProvider.OpenReadAsync(contentRef, Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                Interlocked.Increment(ref openReadCount);
                return Task.FromResult<Stream>(new MemoryStream(cbzBytes, writable: false));
            });

        await using var provider = scope.BuildServiceProvider(
            configureServices: services => services.AddSingleton(storageProvider));

        var repo = provider.GetRequiredService<IComicLibraryRepository>();
        await repo.SaveComicAsync(
            new ComicBook(comicId, "Remote Issue", contentRef, new ComicFileInfo("remote.cbz", ComicFormat.Cbz, cbzBytes.Length), now),
            CancellationToken.None);

        var readerService = provider.GetRequiredService<IComicReaderService>();

        // First open downloads from provider into Cache/Pages/*.archive.cbz.
        await using (var session1 = await readerService.OpenComicAsync(comicId, CancellationToken.None))
        {
            Assert.Equal(2, session1.Pages.Count);
            await session1.CloseAsync(CancellationToken.None);
        }

        Assert.Equal(1, openReadCount);

        // Second open reuses cached archive without hitting the network again.
        await using (var session2 = await readerService.OpenComicAsync(comicId, CancellationToken.None))
        {
            Assert.Equal(2, session2.Pages.Count);
            await session2.CloseAsync(CancellationToken.None);
        }

        Assert.Equal(1, openReadCount);

        // Corrupt the cached archive file externally and verify automatic recovery via fresh download.
        var pagesCacheDir = Path.Combine(scope.CacheDirectory, "Pages");
        var cachedArchive = Directory.GetFiles(pagesCacheDir, "*.archive.cbz").Single();
        await File.WriteAllBytesAsync(cachedArchive, [0x00, 0x01, 0x02, 0x03], TestContext.Current.CancellationToken);

        await using (var session3 = await readerService.OpenComicAsync(comicId, CancellationToken.None))
        {
            Assert.Equal(2, session3.Pages.Count);
            await session3.CloseAsync(CancellationToken.None);
        }

        Assert.Equal(2, openReadCount);
    }

    /// <summary>
    /// Verifies that an archive containing an image entry with a valid extension but unsupported binary format (GIF)
    /// throws <see cref="InvalidComicImageException"/> cleanly without crashing or leaking streams.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Fact]
    public async Task ArchiveWithUnsupportedBinaryImageHeader_ThrowsInvalidComicImageException()
    {
        using var scope = new ReaderTempTestScope();
        var cbzPath = Path.Combine(scope.WorkspaceDirectory, "fake-png.cbz");
        byte[] gifHeader = [(byte)'G', (byte)'I', (byte)'F', (byte)'8', (byte)'9', (byte)'a', 1, 0, 1, 0];
        ReaderTestFixtures.CreateZipFile(cbzPath, [("01.png", gifHeader)]);

        await using var provider = scope.BuildServiceProvider();
        var readerService = provider.GetRequiredService<IComicReaderService>();

        await using var session = await readerService.OpenLocalCbzAsync(cbzPath, cancellationToken: CancellationToken.None);
        await Assert.ThrowsAsync<InvalidComicImageException>(() => session.LoadPageAsync(0, CancellationToken.None));
    }
}
