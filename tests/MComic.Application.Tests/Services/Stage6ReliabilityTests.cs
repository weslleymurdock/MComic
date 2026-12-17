using MComic.Application.Abstractions.Common;
using MComic.Application.Abstractions.Persistence;
using MComic.Application.Abstractions.Providers;
using MComic.Application.Contracts;
using MComic.Application.Services;
using MComic.Domain.Entities;
using MComic.Domain.Enums;
using MComic.Domain.ValueObjects;
using NSubstitute;
using Xunit;

namespace MComic.Application.Tests.Services;

/// <summary>
/// Validates Stage 6 application-layer reliability contracts including discovery-to-library synchronization
/// and bounded global download concurrency.
/// </summary>
public sealed class Stage6ReliabilityTests
{
    /// <summary>
    /// Verifies that discovering comics persists new items into <see cref="IComicLibraryRepository"/>
    /// and merges updates for existing comics without overwriting favorite status or reading progress.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Fact]
    public async Task DiscoverComicsAsync_PersistsNewAndPreservesExistingUserState()
    {
        var now = new DateTimeOffset(2026, 6, 1, 10, 0, 0, TimeSpan.Zero);
        var comicId = ComicId.Create("google-drive:comic-1");
        var contentRef = new ProviderContentReference("google-drive", "file-1");
        var fileInfo = new ComicFileInfo("issue-01.cbz", ComicFormat.Cbz, 1024);

        var existing = new ComicBook(comicId, "Old Title", contentRef, fileInfo, now.AddDays(-2), declaredPageCount: 10);
        existing.MarkAsFavorite(now.AddDays(-1));
        existing.UpdateReadingProgress(4, 0.5, now.AddHours(-2), ReadingDirection.RightToLeft);

        var discovered = new ComicBook(
            comicId,
            "Updated Title",
            contentRef,
            fileInfo,
            now,
            description: "Fresh description",
            coverReference: new ProviderContentReference("google-drive", "cover-1"));

        var provider = Substitute.For<IComicProvider>();
        provider.ProviderId.Returns("google-drive");
        provider.DiscoverComicsAsync(Arg.Any<ProviderContentReference>(), Arg.Any<CancellationToken>())
            .Returns([discovered]);

        var registry = new ComicProviderRegistry([provider], []);
        var repository = Substitute.For<IComicLibraryRepository>();
        repository.GetComicByIdAsync(comicId, Arg.Any<CancellationToken>()).Returns(existing);

        ComicBook? savedComic = null;
        repository.SaveComicAsync(Arg.Do<ComicBook>(c => savedComic = c), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask);

        var clock = Substitute.For<IDateTimeProvider>();
        clock.UtcNow.Returns(now);

        var service = new ComicDiscoveryService(registry, repository, clock);

        var response = await service.DiscoverComicsAsync(
            new DiscoverComicsRequest("google-drive", "folder-1"),
            CancellationToken.None);

        Assert.Single(response.Comics);
        Assert.NotNull(savedComic);
        Assert.Equal("Updated Title", savedComic!.Title);
        Assert.Equal("Fresh description", savedComic.Description);
        Assert.Equal("cover-1", savedComic.CoverReference?.ResourceId);
        Assert.True(savedComic.IsFavorite);
        Assert.Equal(4, savedComic.ReadingProgress.CurrentPageIndex);
        Assert.Equal(ReadingDirection.RightToLeft, savedComic.ReadingProgress.ReadingDirection);
        Assert.True(response.Comics[0].IsFavorite);
    }

    /// <summary>
    /// Verifies that <see cref="DownloadExecutionCoordinator"/> enforces the configured global concurrency bound
    /// across distinct comics and releases slots cleanly upon cancellation or disposal.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Fact]
    public async Task DownloadExecutionCoordinator_BoundsGlobalConcurrencyAndReleasesOnCancellation()
    {
        var coordinator = new DownloadExecutionCoordinator(maxConcurrentDownloads: 2);
        Assert.Equal(2, coordinator.MaxConcurrentDownloads);

        var lease1 = await coordinator.AcquireAsync(ComicId.Create("comic-1"), CancellationToken.None);
        var lease2 = await coordinator.AcquireAsync(ComicId.Create("comic-2"), CancellationToken.None);

        Assert.True(coordinator.IsDownloadActive(ComicId.Create("comic-1")));
        Assert.True(coordinator.IsDownloadActive(ComicId.Create("comic-2")));

        using var cts = new CancellationTokenSource();
        var pendingLease3 = coordinator.AcquireAsync(ComicId.Create("comic-3"), cts.Token);

        await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.False(pendingLease3.IsCompleted);
        Assert.False(coordinator.IsDownloadActive(ComicId.Create("comic-3")));

        // Cancel the waiting 3rd download and verify cancellation is clean and does not leak slots.
        await cts.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pendingLease3);

        // Release one active lease and verify a 4th comic can now acquire immediately.
        lease1.Dispose();
        Assert.False(coordinator.IsDownloadActive(ComicId.Create("comic-1")));

        using var lease4 = await coordinator.AcquireAsync(ComicId.Create("comic-4"), CancellationToken.None);
        Assert.True(coordinator.IsDownloadActive(ComicId.Create("comic-4")));

        lease2.Dispose();
    }
}
