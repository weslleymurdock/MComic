using MComic.Application.Abstractions.Persistence;
using MComic.Application.Abstractions.Storage;
using MComic.Application.Contracts;
using MComic.Application.Services;
using MComic.Domain.Entities;
using MComic.Domain.Enums;
using MComic.Domain.ValueObjects;
using MComic.Reader.Models;
using MComic.Reader.Sessions;
using MComic.Reader.Tests.TestHelpers;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace MComic.Reader.Tests.Sessions;

/// <summary>
/// Integration and unit tests verifying reading progress restoration, persistence, page-count reconciliation,
/// completion state, and write throttling during rapid navigation.
/// </summary>
public sealed class ReadingProgressIntegrationTests
{
    /// <summary>
    /// Verifies that reading progress, reading direction, and completion state persist through
    /// <see cref="IReadingProgressService"/> and restore accurately across sessions.
    /// </summary>
    [Fact]
    public async Task Session_PersistsAndRestoresProgressDirectionAndCompletion()
    {
        using var scope = new ReaderTempTestScope();
        var clock = new FakeDateTimeProvider(new DateTimeOffset(2026, 7, 1, 10, 0, 0, TimeSpan.Zero));

        await using var provider = scope.BuildServiceProvider(
            clock: clock,
            configureReader: o =>
            {
                o.PrefetchAheadCount = 0;
                o.ProgressPersistenceMinInterval = TimeSpan.Zero;
            });

        var libraryRepository = provider.GetRequiredService<IComicLibraryRepository>();
        var localStorage = provider.GetRequiredService<ILocalComicStorage>();
        var readerService = provider.GetRequiredService<IComicReaderService>();

        var comicId = ComicId.Create("local:progress-test-1");
        var fileInfo = new ComicFileInfo("issue1.cbz", ComicFormat.Cbz);
        var comic = new ComicBook(
            comicId,
            "Progress Issue",
            new ProviderContentReference("local", "issue1"),
            fileInfo,
            clock.UtcNow);
        await libraryRepository.SaveComicAsync(comic, CancellationToken.None);

        await using var zip = ReaderTestFixtures.CreateZipStream(
        [
            ("1.jpg", ReaderTestFixtures.CreateValidJpegBytes(400, 600)),
            ("2.jpg", ReaderTestFixtures.CreateValidJpegBytes(400, 600)),
            ("3.jpg", ReaderTestFixtures.CreateValidJpegBytes(400, 600)),
            ("4.jpg", ReaderTestFixtures.CreateValidJpegBytes(400, 600)),
        ]);
        await localStorage.SaveContentAsync(comicId, fileInfo, zip, CancellationToken.None);

        // Session 1: navigate to page 2 and change direction to RightToLeft.
        await using (var session1 = await readerService.OpenComicAsync(comicId, CancellationToken.None))
        {
            await session1.SetReadingDirectionAsync(ReadingDirection.RightToLeft, CancellationToken.None);
            await session1.MoveToPageAsync(2, CancellationToken.None);
            await session1.CloseAsync(CancellationToken.None);
        }

        // Session 2: verify restoration, then move to last page (completion).
        await using (var session2 = await readerService.OpenComicAsync(comicId, CancellationToken.None))
        {
            Assert.Equal(2, session2.NavigationState.CurrentPageIndex);
            Assert.Equal(ReadingDirection.RightToLeft, session2.NavigationState.ReadingDirection);
            Assert.False(session2.NavigationState.IsCompleted);

            await session2.MoveLastAsync(CancellationToken.None);
            Assert.True(session2.NavigationState.IsCompleted);
            await session2.CloseAsync(CancellationToken.None);
        }

        // Session 3: verify completion persisted.
        var progressService = provider.GetRequiredService<IReadingProgressService>();
        var saved = await progressService.GetProgressAsync(comicId.Value, CancellationToken.None);
        Assert.Equal(3, saved.CurrentPageIndex);
        Assert.Equal(4, saved.TotalPages);
        Assert.True(saved.IsCompleted);
        Assert.Equal(ReadingDirection.RightToLeft, saved.ReadingDirection);
    }

    /// <summary>
    /// Verifies that when a comic's page count shrinks after progress was persisted, opening the session
    /// clamps the restored page index cleanly to the new valid range.
    /// </summary>
    [Fact]
    public async Task OpenComicAsync_ShrunkPageCount_ClampsPersistedPageIndexSafely()
    {
        using var scope = new ReaderTempTestScope();
        var clock = new FakeDateTimeProvider(new DateTimeOffset(2026, 7, 1, 10, 0, 0, TimeSpan.Zero));
        await using var provider = scope.BuildServiceProvider(clock: clock, configureReader: o => o.PrefetchAheadCount = 0);

        var libraryRepository = provider.GetRequiredService<IComicLibraryRepository>();
        var localStorage = provider.GetRequiredService<ILocalComicStorage>();
        var progressService = provider.GetRequiredService<IReadingProgressService>();
        var readerService = provider.GetRequiredService<IComicReaderService>();

        var comicId = ComicId.Create("local:shrunk-comic");
        var fileInfo = new ComicFileInfo("shrunk.cbz", ComicFormat.Cbz);
        var comic = new ComicBook(
            comicId,
            "Shrunk Comic",
            new ProviderContentReference("local", "shrunk"),
            fileInfo,
            clock.UtcNow,
            declaredPageCount: 10);
        await libraryRepository.SaveComicAsync(comic, CancellationToken.None);

        // Persist progress at page index 8 (out of 10).
        await progressService.UpdateProgressAsync(
            new UpdateReadingProgressRequest(comicId.Value, PageIndex: 8, LastPosition: 0.0, ReadingDirection.LeftToRight),
            CancellationToken.None);

        // Actual local CBZ now only has 3 pages (indexes 0..2).
        await using var zip = ReaderTestFixtures.CreateZipStream(
        [
            ("1.png", ReaderTestFixtures.CreateValidPngBytes(200, 300)),
            ("2.png", ReaderTestFixtures.CreateValidPngBytes(200, 300)),
            ("3.png", ReaderTestFixtures.CreateValidPngBytes(200, 300)),
        ]);
        await localStorage.SaveContentAsync(comicId, fileInfo, zip, CancellationToken.None);

        await using var session = await readerService.OpenComicAsync(comicId, CancellationToken.None);

        Assert.Equal(3, session.Pages.Count);
        Assert.Equal(2, session.NavigationState.CurrentPageIndex);
    }

    /// <summary>
    /// Verifies that rapid navigation within <see cref="ReaderOptions.ProgressPersistenceMinInterval"/> avoids
    /// excessive database writes while flushing the final page on session close.
    /// </summary>
    [Fact]
    public async Task RapidNavigation_ThrottlesIntermediateWritesAndFlushesOnClose()
    {
        using var scope = new ReaderTempTestScope();
        var clock = new FakeDateTimeProvider(new DateTimeOffset(2026, 7, 1, 10, 0, 0, TimeSpan.Zero));
        var mockProgressService = Substitute.For<IReadingProgressService>();

        var comicId = ComicId.Create("local:rapid-nav");
        mockProgressService.GetProgressAsync(comicId.Value, Arg.Any<CancellationToken>())
            .Returns(new ReadingProgressDto(
                comicId.Value,
                CurrentPageIndex: 0,
                TotalPages: 6,
                LastPosition: 0.0,
                ReadingDirection.LeftToRight,
                HasStarted: false,
                IsCompleted: false,
                CompletionPercentage: 0.0,
                LastUpdatedAt: clock.UtcNow));

        mockProgressService.UpdateProgressAsync(Arg.Any<UpdateReadingProgressRequest>(), Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                var req = callInfo.Arg<UpdateReadingProgressRequest>();
                return new ReadingProgressDto(
                    req.ComicId,
                    req.PageIndex,
                    TotalPages: 6,
                    req.LastPosition,
                    req.ReadingDirection ?? ReadingDirection.LeftToRight,
                    HasStarted: true,
                    IsCompleted: req.PageIndex == 5,
                    CompletionPercentage: ((req.PageIndex + 1.0) / 6.0) * 100.0,
                    LastUpdatedAt: clock.UtcNow);
            });

        await using var provider = scope.BuildServiceProvider(
            clock: clock,
            configureReader: o =>
            {
                o.PrefetchAheadCount = 0;
                o.ProgressPersistenceMinInterval = TimeSpan.FromSeconds(5);
            },
            configureServices: services => services.AddSingleton(mockProgressService));

        var libraryRepository = provider.GetRequiredService<IComicLibraryRepository>();
        var localStorage = provider.GetRequiredService<ILocalComicStorage>();
        var readerService = provider.GetRequiredService<IComicReaderService>();

        var fileInfo = new ComicFileInfo("rapid.cbz", ComicFormat.Cbz);
        var comic = new ComicBook(
            comicId,
            "Rapid Comic",
            new ProviderContentReference("local", "rapid"),
            fileInfo,
            clock.UtcNow);
        await libraryRepository.SaveComicAsync(comic, CancellationToken.None);

        var img = ReaderTestFixtures.CreateValidPngBytes(100, 150);
        await using var zip = ReaderTestFixtures.CreateZipStream(
        [
            ("1.png", img), ("2.png", img), ("3.png", img), ("4.png", img), ("5.png", img), ("6.png", img),
        ]);
        await localStorage.SaveContentAsync(comicId, fileInfo, zip, CancellationToken.None);

        await using (var session = await readerService.OpenComicAsync(comicId, CancellationToken.None))
        {
            // Flip rapidly through pages 1, 2, 3, 4 without advancing clock past 5s debounce.
            await session.MoveNextAsync(CancellationToken.None); // page 1 (persists immediately as first write)
            clock.CurrentUtcNow = clock.CurrentUtcNow.AddMilliseconds(200);
            await session.MoveNextAsync(CancellationToken.None); // page 2 (throttled)
            clock.CurrentUtcNow = clock.CurrentUtcNow.AddMilliseconds(200);
            await session.MoveNextAsync(CancellationToken.None); // page 3 (throttled)
            clock.CurrentUtcNow = clock.CurrentUtcNow.AddMilliseconds(200);
            await session.MoveNextAsync(CancellationToken.None); // page 4 (throttled)

            await mockProgressService.Received(1).UpdateProgressAsync(
                Arg.Any<UpdateReadingProgressRequest>(),
                Arg.Any<CancellationToken>());

            // Closing flushes the final dirty page (page 4).
            await session.CloseAsync(CancellationToken.None);
        }

        await mockProgressService.Received(2).UpdateProgressAsync(
            Arg.Any<UpdateReadingProgressRequest>(),
            Arg.Any<CancellationToken>());
        await mockProgressService.Received(1).UpdateProgressAsync(
            Arg.Is<UpdateReadingProgressRequest>(r => r.PageIndex == 4),
            Arg.Any<CancellationToken>());
    }
}
