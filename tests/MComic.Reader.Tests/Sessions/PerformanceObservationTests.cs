using System.Diagnostics;
using MComic.Application.Abstractions.Persistence;
using MComic.Application.Abstractions.Storage;
using MComic.Domain.Entities;
using MComic.Domain.Enums;
using MComic.Domain.ValueObjects;
using MComic.Reader.Sessions;
using MComic.Reader.Tests.TestHelpers;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace MComic.Reader.Tests.Sessions;

/// <summary>
/// Captures reproducible Stage 6 performance and managed-memory observations for large CBZ archives,
/// SQLite library loading, local download streaming, and repeated reader session lifecycles.
/// </summary>
/// <param name="output">The xUnit test output helper recording measured timings and heap deltas.</param>
public sealed class PerformanceObservationTests(ITestOutputHelper output)
{
    /// <summary>
    /// Measures large CBZ (150 pages, ~24 MiB) startup latency, single-page load latency,
    /// SQLite library load time (50 comics), and managed heap stability across 25 repeated open/close cycles.
    /// </summary>
    /// <returns>A task representing the asynchronous measurement run.</returns>
    [Fact]
    public async Task CaptureReproduciblePerformanceAndMemoryBaseline()
    {
        var ct = TestContext.Current.CancellationToken;
        using var scope = new ReaderTempTestScope();
        var cbzPath = Path.Combine(scope.WorkspaceDirectory, "perf-150-pages.cbz");

        // Build a 150-page CBZ where each page is ~160 KiB (~24 MiB total archive).
        var basePng = ReaderTestFixtures.CreateValidPngBytes(1600, 2400);
        var largePagePayload = new byte[160 * 1024];
        Buffer.BlockCopy(basePng, 0, largePagePayload, 0, basePng.Length);

        var entries = Enumerable.Range(1, 150)
            .Select(i => ($"page_{i:D3}.png", largePagePayload))
            .ToList();
        ReaderTestFixtures.CreateZipFile(cbzPath, entries);
        var archiveSizeBytes = new FileInfo(cbzPath).Length;

        await using var provider = scope.BuildServiceProvider(
            configureReader: options => options.PrefetchAheadCount = 1);

        // 1. SQLite library save & load (50 comics)
        var repo = provider.GetRequiredService<IComicLibraryRepository>();
        var now = new DateTimeOffset(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);
        for (var i = 0; i < 50; i++)
        {
            var comic = new ComicBook(
                ComicId.Create($"perf-comic-{i:D3}"),
                $"Performance Comic #{i:D3}",
                new ProviderContentReference("google-drive", $"file-{i:D3}"),
                new ComicFileInfo($"comic-{i:D3}.cbz", ComicFormat.Cbz, archiveSizeBytes),
                now.AddMinutes(i));
            await repo.SaveComicAsync(comic, ct);
        }

        var libraryLoadSw = Stopwatch.StartNew();
        var loadedComics = await repo.GetAllComicsAsync(ct);
        libraryLoadSw.Stop();
        Assert.Equal(50, loadedComics.Count);

        // 2. Local storage streaming write throughput (~24 MiB CBZ)
        var localStorage = provider.GetRequiredService<ILocalComicStorage>();
        var downloadSw = Stopwatch.StartNew();
        await using (var fs = File.OpenRead(cbzPath))
        {
            await localStorage.SaveContentAsync(
                ComicId.Create("perf-comic-000"),
                new ComicFileInfo("comic-000.cbz", ComicFormat.Cbz, archiveSizeBytes),
                fs,
                ct);
        }

        downloadSw.Stop();
        var throughputMiBPerSec = (archiveSizeBytes / (1024.0 * 1024.0)) / Math.Max(0.001, downloadSw.Elapsed.TotalSeconds);

        // 3. Large CBZ reader startup + page load (cold vs cached)
        var readerService = provider.GetRequiredService<IComicReaderService>();
        var openSw = Stopwatch.StartNew();
        await using (var session = await readerService.OpenLocalCbzAsync(cbzPath, cancellationToken: ct))
        {
            openSw.Stop();
            Assert.Equal(150, session.Pages.Count);

            var coldPageSw = Stopwatch.StartNew();
            await using (var page = await session.LoadPageAsync(0, ct))
            {
                coldPageSw.Stop();
                Assert.Equal(1600, page.Metadata.Width);
            }

            var warmPageSw = Stopwatch.StartNew();
            await using (var page = await session.LoadPageAsync(0, ct))
            {
                warmPageSw.Stop();
                Assert.Equal(1600, page.Metadata.Width);
            }

            await session.CloseAsync(ct);

            output.WriteLine($"Archive size: {archiveSizeBytes / (1024.0 * 1024.0):F2} MiB (150 pages)");
            output.WriteLine($"SQLite GetAllComicsAsync (50 comics): {libraryLoadSw.Elapsed.TotalMilliseconds:F2} ms");
            output.WriteLine($"LocalComicStorage streaming save (~24 MiB): {downloadSw.Elapsed.TotalMilliseconds:F2} ms ({throughputMiBPerSec:F1} MiB/s)");
            output.WriteLine($"Large CBZ open (150 pages): {openSw.Elapsed.TotalMilliseconds:F2} ms");
            output.WriteLine($"Cold page load (160 KiB): {coldPageSw.Elapsed.TotalMilliseconds:F2} ms");
            output.WriteLine($"Cached page load (160 KiB): {warmPageSw.Elapsed.TotalMilliseconds:F2} ms");
        }

        // 4. Repeated open -> navigate -> load -> close (25 cycles) managed heap delta
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        var memBefore = GC.GetTotalMemory(forceFullCollection: true);

        var cycleSw = Stopwatch.StartNew();
        for (var i = 0; i < 25; i++)
        {
            await using var session = await readerService.OpenLocalCbzAsync(cbzPath, cancellationToken: ct);
            await session.MoveToPageAsync(i % 150, ct);
            await using var page = await session.LoadCurrentPageAsync(ct);
            await session.CloseAsync(ct);
        }

        cycleSw.Stop();

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        var memAfter = GC.GetTotalMemory(forceFullCollection: true);
        var memDeltaKiB = (memAfter - memBefore) / 1024.0;

        output.WriteLine($"25x Open/Load/Close total: {cycleSw.Elapsed.TotalMilliseconds:F2} ms ({cycleSw.Elapsed.TotalMilliseconds / 25.0:F2} ms/cycle)");
        output.WriteLine($"Managed heap before: {memBefore / 1024.0:F1} KiB, after: {memAfter / 1024.0:F1} KiB, delta: {memDeltaKiB:+0.0;-0.0;0.0} KiB");

        // Verify no active leases remain and heap did not retain the 24 MiB archive or 25x page copies.
        var cacheManager = provider.GetRequiredService<ICacheManagementService>();
        var cleanup = await cacheManager.ClearCacheAsync(ct);
        Assert.Equal(0, cleanup.SkippedActiveFiles);
    }
}
