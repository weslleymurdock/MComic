using MComic.Application.Abstractions.Common;
using MComic.Application.Abstractions.Persistence;
using MComic.Application.Abstractions.Providers;
using MComic.Application.Abstractions.Storage;
using MComic.Application.Exceptions;
using MComic.Application.Services;
using MComic.Domain.Entities;
using MComic.Domain.Enums;
using MComic.Domain.ValueObjects;
using NSubstitute;
using Xunit;

namespace MComic.Application.Tests.Services;

/// <summary>
/// Verifies collection retrieval, comic detail queries, and metadata refresh in <see cref="ComicCatalogService"/>.
/// </summary>
public sealed class ComicCatalogServiceTests
{
    /// <summary>
    /// Fixed reference timestamp for deterministic tests.
    /// </summary>
    private static readonly DateTimeOffset BaseTime = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// Verifies that <see cref="ComicCatalogService.GetCollectionsAsync"/> returns mapped collections from the repository.
    /// </summary>
    [Fact]
    public async Task GetCollectionsAsync_ReturnsStoredCollections()
    {
        var repo = Substitute.For<IComicLibraryRepository>();
        var col = new ComicCollection(CollectionId.Create("col-1"), "Favorites");
        col.AddComic(ComicId.Create("comic-1"));

        repo.GetCollectionsAsync(Arg.Any<CancellationToken>()).Returns([col]);

        var service = CreateService(repo: repo);
        var response = await service.GetCollectionsAsync(TestContext.Current.CancellationToken);

        var dto = Assert.Single(response.Collections);
        Assert.Equal("col-1", dto.Id);
        Assert.Equal("Favorites", dto.Name);
        Assert.Equal(1, dto.ComicCount);
    }

    /// <summary>
    /// Verifies that <see cref="ComicCatalogService.GetComicDetailsAsync"/> includes offline availability and throws when missing.
    /// </summary>
    [Fact]
    public async Task GetComicDetailsAsync_ReturnsDetailsWithOfflineStatus_AndThrowsWhenMissing()
    {
        var repo = Substitute.For<IComicLibraryRepository>();
        var storage = Substitute.For<ILocalComicStorage>();

        var comicId = ComicId.Create("comic-1");
        var comic = new ComicBook(
            comicId,
            "Saga #1",
            new ProviderContentReference("test-provider", "file-1"),
            new ComicFileInfo("saga-01.cbz", ComicFormat.Cbz, 4096),
            BaseTime,
            declaredPageCount: 44);

        repo.GetComicByIdAsync(comicId, Arg.Any<CancellationToken>()).Returns(comic);
        storage.ExistsAsync(comicId, Arg.Any<CancellationToken>()).Returns(true);

        var service = CreateService(repo: repo, storage: storage);

        var details = await service.GetComicDetailsAsync("comic-1", TestContext.Current.CancellationToken);
        Assert.Equal("Saga #1", details.Title);
        Assert.True(details.IsAvailableOffline);
        Assert.Equal(44, details.PageCount);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            service.GetComicDetailsAsync("missing-comic", TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<ValidationException>(() =>
            service.GetComicDetailsAsync(" ", TestContext.Current.CancellationToken));
    }

    /// <summary>
    /// Verifies that <see cref="ComicCatalogService.GetComicMetadataAsync"/> can refresh metadata from the comic's provider and persist it.
    /// </summary>
    [Fact]
    public async Task GetComicMetadataAsync_RefreshesFromProviderWhenRequested()
    {
        var repo = Substitute.For<IComicLibraryRepository>();
        var provider = Substitute.For<IComicProvider>();
        provider.ProviderId.Returns("test-provider");

        var comicId = ComicId.Create("comic-1");
        var contentRef = new ProviderContentReference("test-provider", "file-1");
        var comic = new ComicBook(
            comicId,
            "Saga #1",
            contentRef,
            new ComicFileInfo("saga-01.cbz", ComicFormat.Cbz),
            BaseTime);

        var refreshed = new ComicMetadata(
            writers: ["Brian K. Vaughan"],
            artists: ["Fiona Staples"],
            publisher: "Image Comics");

        repo.GetComicByIdAsync(comicId, Arg.Any<CancellationToken>()).Returns(comic);
        provider.GetMetadataAsync(contentRef, Arg.Any<CancellationToken>()).Returns(refreshed);

        var clock = Substitute.For<IDateTimeProvider>();
        clock.UtcNow.Returns(BaseTime.AddHours(1));

        var service = CreateService(
            repo: repo,
            registry: new ComicProviderRegistry([provider], []),
            clock: clock);

        var metadata = await service.GetComicMetadataAsync(
            "comic-1",
            refreshFromProvider: true,
            TestContext.Current.CancellationToken);

        Assert.Equal("Image Comics", metadata.Publisher);
        Assert.Contains("Brian K. Vaughan", metadata.Writers);
        await repo.Received(1).SaveComicAsync(comic, Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// Creates a <see cref="ComicCatalogService"/> with optional substitute dependencies.
    /// </summary>
    /// <param name="repo">Optional library repository substitute.</param>
    /// <param name="storage">Optional local storage substitute.</param>
    /// <param name="registry">Optional provider registry.</param>
    /// <param name="clock">Optional date/time provider substitute.</param>
    /// <returns>A configured <see cref="ComicCatalogService"/>.</returns>
    private static ComicCatalogService CreateService(
        IComicLibraryRepository? repo = null,
        ILocalComicStorage? storage = null,
        IComicProviderRegistry? registry = null,
        IDateTimeProvider? clock = null)
    {
        return new ComicCatalogService(
            repo ?? Substitute.For<IComicLibraryRepository>(),
            storage ?? Substitute.For<ILocalComicStorage>(),
            registry ?? new ComicProviderRegistry([], []),
            clock ?? Substitute.For<IDateTimeProvider>());
    }
}
