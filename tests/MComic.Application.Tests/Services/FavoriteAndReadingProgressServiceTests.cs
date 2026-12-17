using MComic.Application.Abstractions.Common;
using MComic.Application.Abstractions.Persistence;
using MComic.Application.Contracts;
using MComic.Application.Exceptions;
using MComic.Application.Services;
using MComic.Domain.Entities;
using MComic.Domain.Enums;
using MComic.Domain.Exceptions;
using MComic.Domain.ValueObjects;
using NSubstitute;
using Xunit;

namespace MComic.Application.Tests.Services;

/// <summary>
/// Verifies favorite management and reading progress workflows in <see cref="FavoriteService"/> and <see cref="ReadingProgressService"/>.
/// </summary>
public sealed class FavoriteAndReadingProgressServiceTests
{
    /// <summary>
    /// Fixed reference timestamp for deterministic tests.
    /// </summary>
    private static readonly DateTimeOffset BaseTime = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// Verifies that <see cref="FavoriteService"/> lists favorites, toggles favorite status, and rejects missing or invalid comics.
    /// </summary>
    [Fact]
    public async Task FavoriteService_ManagesFavoritesCorrectly()
    {
        var repo = Substitute.For<IComicLibraryRepository>();
        var clock = Substitute.For<IDateTimeProvider>();
        clock.UtcNow.Returns(BaseTime.AddMinutes(5));

        var comic = CreateComic("comic-1", pageCount: 10);
        repo.GetComicByIdAsync(comic.Id, Arg.Any<CancellationToken>()).Returns(comic);
        repo.GetFavoriteComicsAsync(Arg.Any<CancellationToken>()).Returns([comic]);

        var service = new FavoriteService(repo, clock);

        var updated = await service.SetFavoriteAsync(
            new SetFavoriteRequest("comic-1", true),
            TestContext.Current.CancellationToken);

        Assert.True(updated.IsFavorite);
        Assert.True(comic.IsFavorite);
        await repo.Received(1).SaveComicAsync(comic, Arg.Any<CancellationToken>());

        var favorites = await service.GetFavoritesAsync(TestContext.Current.CancellationToken);
        Assert.Single(favorites);

        await Assert.ThrowsAsync<ValidationException>(() =>
            service.SetFavoriteAsync(new SetFavoriteRequest("", true), TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<NotFoundException>(() =>
            service.SetFavoriteAsync(new SetFavoriteRequest("missing", true), TestContext.Current.CancellationToken));
    }

    /// <summary>
    /// Verifies that <see cref="ReadingProgressService"/> updates, completes, and resets reading progress while propagating domain validation.
    /// </summary>
    [Fact]
    public async Task ReadingProgressService_UpdatesCompletesAndResetsProgress()
    {
        var libraryRepo = Substitute.For<IComicLibraryRepository>();
        var progressRepo = Substitute.For<IReadingProgressRepository>();
        var clock = Substitute.For<IDateTimeProvider>();
        clock.UtcNow.Returns(BaseTime.AddMinutes(10));

        var comic = CreateComic("comic-1", pageCount: 5);
        libraryRepo.GetComicByIdAsync(comic.Id, Arg.Any<CancellationToken>()).Returns(comic);

        var service = new ReadingProgressService(libraryRepo, progressRepo, clock);

        var updated = await service.UpdateProgressAsync(
            new UpdateReadingProgressRequest("comic-1", PageIndex: 2, LastPosition: 0.5, ReadingDirection.RightToLeft),
            TestContext.Current.CancellationToken);

        Assert.Equal(2, updated.CurrentPageIndex);
        Assert.Equal(60.0, updated.CompletionPercentage);
        Assert.Equal(ReadingDirection.RightToLeft, updated.ReadingDirection);
        await progressRepo.Received(1).SaveAsync(comic.ReadingProgress, Arg.Any<CancellationToken>());
        await libraryRepo.Received(1).SaveComicAsync(comic, Arg.Any<CancellationToken>());

        var completed = await service.MarkAsCompletedAsync("comic-1", TestContext.Current.CancellationToken);
        Assert.True(completed.IsCompleted);
        Assert.Equal(100.0, completed.CompletionPercentage);

        var reset = await service.ResetProgressAsync("comic-1", TestContext.Current.CancellationToken);
        Assert.False(reset.IsCompleted);
        Assert.False(reset.HasStarted);
        Assert.Equal(0.0, reset.CompletionPercentage);

        await Assert.ThrowsAsync<DomainValidationException>(() =>
            service.UpdateProgressAsync(
                new UpdateReadingProgressRequest("comic-1", PageIndex: 99),
                TestContext.Current.CancellationToken));
    }

    /// <summary>
    /// Verifies that cancellation tokens are respected before performing repository calls.
    /// </summary>
    [Fact]
    public async Task Services_RespectCancelledToken()
    {
        var libraryRepo = Substitute.For<IComicLibraryRepository>();
        var progressRepo = Substitute.For<IReadingProgressRepository>();
        var clock = Substitute.For<IDateTimeProvider>();

        var favoriteService = new FavoriteService(libraryRepo, clock);
        var progressService = new ReadingProgressService(libraryRepo, progressRepo, clock);

        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => favoriteService.GetFavoritesAsync(cts.Token));
        await Assert.ThrowsAsync<OperationCanceledException>(() => progressService.GetProgressAsync("comic-1", cts.Token));
    }

    /// <summary>
    /// Creates a sample <see cref="ComicBook"/> for tests.
    /// </summary>
    /// <param name="id">The comic identifier.</param>
    /// <param name="pageCount">The declared page count.</param>
    /// <returns>A configured <see cref="ComicBook"/>.</returns>
    private static ComicBook CreateComic(string id, int pageCount)
    {
        return new ComicBook(
            ComicId.Create(id),
            "Test Comic",
            new ProviderContentReference("test-provider", "res-1"),
            new ComicFileInfo("test.cbz", ComicFormat.Cbz),
            BaseTime,
            declaredPageCount: pageCount);
    }
}
