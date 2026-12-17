using MComic.Application.Contracts;
using MComic.Application.Exceptions;
using MComic.Application.Services;
using MComic.App.Tests.TestHelpers;
using MComic.Domain.Enums;
using MComic.Models;
using MComic.Services.Covers;
using MComic.Services.Downloads;
using MComic.Services.Interaction;
using MComic.Services.Localization;
using MComic.Services.Navigation;
using MComic.Services.Providers;
using MComic.ViewModels;
using NSubstitute;
using Xunit;

namespace MComic.App.Tests;

/// <summary>
/// Unit tests for <see cref="HomeViewModel"/>, <see cref="LibraryViewModel"/>, and <see cref="DiscoverViewModel"/>.
/// </summary>
public sealed class HomeLibraryDiscoverTests
{
    /// <summary>
    /// Verifies that <see cref="HomeViewModel"/> populates all shelves from catalog data and navigates cleanly.
    /// </summary>
    [Fact]
    public async Task HomeViewModel_LoadAsync_PopulatesShelvesAndNavigates()
    {
        var catalog = Substitute.For<IComicCatalogService>();
        var inProgress = PresentationTestFixtures.CreateComicDetails(
            "c1", "Alpha", isFavorite: true, hasStarted: true, isCompleted: false, completionPercentage: 40.0);
        var completed = PresentationTestFixtures.CreateComicDetails(
            "c2", "Beta", isFavorite: false, hasStarted: true, isCompleted: true, completionPercentage: 100.0);
        catalog.GetLibraryComicsAsync(Arg.Any<CancellationToken>()).Returns([inProgress, completed]);
        catalog.GetCollectionsAsync(Arg.Any<CancellationToken>())
            .Returns(new GetCollectionsResponse([new ComicCollectionDto("col1", "Sci-Fi", "Desc", 2, "google-drive", "folder-1")]));

        var cover = Substitute.For<IComicCoverService>();
        var navigation = Substitute.For<INavigationService>();
        var vm = new HomeViewModel(catalog, cover, navigation, new LocalizationService(), new ImmediateUiDispatcher());

        var ct = TestContext.Current.CancellationToken;
        await vm.LoadAsync(ct);

        Assert.False(vm.IsEmpty);
        Assert.Single(vm.ContinueReading);
        Assert.Equal("c1", vm.ContinueReading[0].Id);
        Assert.Equal(2, vm.RecentlyAdded.Count);
        Assert.Equal(2, vm.RecentComics.Count);
        Assert.Single(vm.Favorites);
        Assert.Single(vm.Collections);

        await vm.ResumeReadingCommand.ExecuteAsync(vm.ContinueReading[0], ct);
        await navigation.Received(1).OpenReaderAsync("c1", Arg.Any<CancellationToken>());

        await vm.OpenDetailsCommand.ExecuteAsync(vm.RecentlyAdded[0], ct);
        await navigation.Received(1).OpenComicDetailsAsync(vm.RecentlyAdded[0].Id, Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// Verifies that <see cref="HomeViewModel"/> sets empty state when no library data exists and error state on failure.
    /// </summary>
    [Fact]
    public async Task HomeViewModel_EmptyAndErrorStates_WorkCorrectly()
    {
        var catalog = Substitute.For<IComicCatalogService>();
        catalog.GetLibraryComicsAsync(Arg.Any<CancellationToken>()).Returns([]);
        catalog.GetCollectionsAsync(Arg.Any<CancellationToken>()).Returns(new GetCollectionsResponse([]));

        var vm = new HomeViewModel(
            catalog,
            Substitute.For<IComicCoverService>(),
            Substitute.For<INavigationService>(),
            new LocalizationService(),
            new ImmediateUiDispatcher());

        var ct = TestContext.Current.CancellationToken;
        await vm.LoadAsync(ct);
        Assert.True(vm.IsEmpty);
        Assert.False(vm.HasError);

        catalog.GetLibraryComicsAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromException<IReadOnlyList<ComicDetailsDto>>(new InvalidOperationException("db error")));

        await vm.LoadAsync(ct);
        Assert.True(vm.HasError);
        Assert.NotNull(vm.ErrorMessage);
    }

    /// <summary>
    /// Verifies that <see cref="LibraryViewModel"/> supports search, filtering, sorting, layout toggling, and favorites.
    /// </summary>
    [Fact]
    public async Task LibraryViewModel_SearchFilterSortAndFavorite_WorkCorrectly()
    {
        var catalog = Substitute.For<IComicCatalogService>();
        var comicA = PresentationTestFixtures.CreateComicDetails(
            "a", "Zebra Issue", isFavorite: true, isOffline: false,
            createdAt: new DateTimeOffset(2026, 2, 1, 0, 0, 0, TimeSpan.Zero));
        var comicB = PresentationTestFixtures.CreateComicDetails(
            "b", "Alpha Issue", isFavorite: false, isOffline: true,
            createdAt: new DateTimeOffset(2026, 3, 1, 0, 0, 0, TimeSpan.Zero));
        catalog.GetLibraryComicsAsync(Arg.Any<CancellationToken>()).Returns([comicA, comicB]);

        var favoriteService = Substitute.For<IFavoriteService>();
        favoriteService.SetFavoriteAsync(Arg.Any<SetFavoriteRequest>(), Arg.Any<CancellationToken>())
            .Returns(new ComicSummaryDto("b", "Alpha Issue", ComicFormat.Cbz, 20, true, 0, false, "google-drive", "res-b", null));

        var vm = new LibraryViewModel(
            catalog,
            favoriteService,
            Substitute.For<IComicCoverService>(),
            Substitute.For<INavigationService>(),
            new LocalizationService(),
            new ImmediateUiDispatcher());

        var ct = TestContext.Current.CancellationToken;
        await vm.LoadAsync(ct);
        Assert.Equal(["Alpha Issue", "Zebra Issue"], vm.FilteredComics.Select(c => c.Title).ToArray());

        vm.SelectedFilter = LibraryFilterOption.Downloaded;
        Assert.Single(vm.FilteredComics);
        Assert.Equal("b", vm.FilteredComics[0].Id);

        vm.SelectedFilter = LibraryFilterOption.All;
        vm.SearchQuery = "Zebra";
        Assert.Single(vm.FilteredComics);
        Assert.Equal("a", vm.FilteredComics[0].Id);

        vm.SearchQuery = string.Empty;
        vm.SelectedSort = LibrarySortOption.RecentlyAdded;
        Assert.Equal("b", vm.FilteredComics[0].Id);

        vm.ToggleLayoutCommand.Execute(null);
        Assert.True(vm.IsListLayout);
        Assert.Equal(1, vm.GridSpan);

        await vm.ToggleFavoriteAsync(vm.FilteredComics[0], ct);
        Assert.True(vm.FilteredComics[0].IsFavorite);
    }

    /// <summary>
    /// Verifies that <see cref="DiscoverViewModel"/> validates URLs, discovers collections/comics, and handles provider errors.
    /// </summary>
    [Fact]
    public async Task DiscoverViewModel_ValidatesUrl_DiscoversContent_AndMapsErrors()
    {
        var discovery = Substitute.For<IComicDiscoveryService>();
        discovery.DiscoverCollectionsAsync(Arg.Any<GetCollectionsRequest>(), Arg.Any<CancellationToken>())
            .Returns(new GetCollectionsResponse([new ComicCollectionDto("col-1", "Volume 1", null, 1, "google-drive", "sub-folder")]));
        discovery.DiscoverComicsAsync(Arg.Any<DiscoverComicsRequest>(), Arg.Any<CancellationToken>())
            .Returns(new DiscoverComicsResponse("google-drive", "folder", [
                new ComicSummaryDto("c1", "Issue #1", ComicFormat.Cbz, 12, false, 0, false, "google-drive", "file-1", null)
            ]));

        var downloadTracker = Substitute.For<IDownloadTrackerService>();
        var vm = new DiscoverViewModel(
            discovery,
            downloadTracker,
            Substitute.For<IComicCoverService>(),
            Substitute.For<INavigationService>(),
            Substitute.For<IDialogService>(),
            Substitute.For<IProviderConfigurationStatusService>(),
            new LocalizationService(),
            new ImmediateUiDispatcher());

        var ct = TestContext.Current.CancellationToken;
        await vm.DiscoverAsync(ct);
        Assert.True(vm.HasValidationError);

        vm.FolderUrl = "https://example.com/not-google-drive";
        await vm.DiscoverAsync(ct);
        Assert.True(vm.HasValidationError);

        vm.FolderUrl = "https://drive.google.com/drive/folders/1AbCdEfGhIjKlMnOp";
        await vm.DiscoverAsync(ct);
        Assert.False(vm.HasValidationError);
        Assert.Single(vm.DiscoveredCollections);
        Assert.Single(vm.DiscoveredComics);

        discovery.DiscoverCollectionsAsync(Arg.Any<GetCollectionsRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException<GetCollectionsResponse>(new ProviderAccessException("google-drive", "Missing key")));

        await vm.DiscoverAsync(ct);
        Assert.True(vm.HasError);
    }
}
