using MComic.Application.Contracts;
using MComic.Application.Services;
using MComic.App.Tests.TestHelpers;
using MComic.Domain.Enums;
using MComic.Domain.ValueObjects;
using MComic.Models;
using MComic.Services.Covers;
using MComic.Services.Downloads;
using MComic.Services.Interaction;
using MComic.Services.Localization;
using MComic.Services.Navigation;
using MComic.ViewModels;
using NSubstitute;
using Xunit;

namespace MComic.App.Tests;

/// <summary>
/// Unit tests for <see cref="ComicDetailsViewModel"/>, <see cref="DownloadsViewModel"/>,
/// and <see cref="DownloadTrackerService"/>.
/// </summary>
public sealed class DetailsAndDownloadsTests
{
    /// <summary>
    /// Verifies that <see cref="ComicDetailsViewModel"/> loads metadata, toggles favorites,
    /// downloads content, and confirms destructive removal of local offline files.
    /// </summary>
    [Fact]
    public async Task ComicDetailsViewModel_LoadsDetails_Downloads_AndRemovesOfflineContent()
    {
        var details = PresentationTestFixtures.CreateComicDetails("c1", "Cosmic #1", isFavorite: false, isOffline: false);
        var catalog = Substitute.For<IComicCatalogService>();
        catalog.GetComicDetailsAsync("c1", Arg.Any<CancellationToken>()).Returns(details);

        var favorites = Substitute.For<IFavoriteService>();
        favorites.SetFavoriteAsync(Arg.Any<SetFavoriteRequest>(), Arg.Any<CancellationToken>())
            .Returns(new ComicSummaryDto("c1", "Cosmic #1", ComicFormat.Cbz, 20, true, 0, false, "google-drive", "res-c1", null));

        var localLibrary = Substitute.For<ILocalLibraryService>();
        localLibrary.IsAvailableOfflineAsync("c1", Arg.Any<CancellationToken>()).Returns(true);

        var downloadService = Substitute.For<IComicDownloadService>();
        downloadService.DownloadComicAsync(Arg.Any<DownloadComicRequest>(), Arg.Any<IProgress<DownloadProgress>?>(), Arg.Any<CancellationToken>())
            .Returns(new ComicDownloadResult(
                "c1",
                false,
                new LocalComicContent(ComicId.Create("c1"), "Comics/c1.cbz", new ComicFileInfo("c1.cbz", ComicFormat.Cbz, 2048), DateTimeOffset.UtcNow)));

        var localization = new LocalizationService();
        var dispatcher = new ImmediateUiDispatcher();
        var tracker = new DownloadTrackerService(downloadService, localization, dispatcher);

        var dialog = Substitute.For<IDialogService>();
        dialog.ConfirmAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>())
            .Returns(Task.FromResult(true));

        using var vm = new ComicDetailsViewModel(
            catalog,
            favorites,
            localLibrary,
            tracker,
            Substitute.For<IComicCoverService>(),
            Substitute.For<INavigationService>(),
            dialog,
            localization,
            dispatcher);

        var ct = TestContext.Current.CancellationToken;
        await vm.LoadAsync("c1", ct);
        Assert.True(vm.HasComic);
        Assert.Equal("Cosmic #1", vm.Title);
        Assert.True(vm.CanDownload);

        await vm.ToggleFavoriteAsync(ct);
        Assert.True(vm.IsFavorite);

        await vm.DownloadAsync(ct);
        Assert.True(vm.IsAvailableOffline);
        Assert.True(vm.CanRemoveDownload);

        await vm.RemoveDownloadAsync(ct);
        Assert.False(vm.IsAvailableOffline);
        await localLibrary.Received(1).RemoveLocalComicContentAsync("c1", Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// Verifies that <see cref="DownloadsViewModel"/> displays failed and downloaded comics,
    /// retries failed downloads, and removes downloaded comics after confirmation.
    /// </summary>
    [Fact]
    public async Task DownloadsViewModel_TracksFailureRetryAndRemoval()
    {
        var downloadService = Substitute.For<IComicDownloadService>();
        var attempts = 0;
        downloadService.DownloadComicAsync(Arg.Any<DownloadComicRequest>(), Arg.Any<IProgress<DownloadProgress>?>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                attempts++;
                if (attempts == 1)
                {
                    return Task.FromException<ComicDownloadResult>(new IOException("network drop"));
                }

                return Task.FromResult(new ComicDownloadResult(
                    "c1",
                    false,
                    new LocalComicContent(ComicId.Create("c1"), "Comics/c1.cbz", new ComicFileInfo("c1.cbz", ComicFormat.Cbz, 4096), DateTimeOffset.UtcNow)));
            });

        var localization = new LocalizationService();
        var dispatcher = new ImmediateUiDispatcher();
        var tracker = new DownloadTrackerService(downloadService, localization, dispatcher);

        var ct = TestContext.Current.CancellationToken;
        await tracker.StartDownloadAsync("c1", "Cosmic #1", cancellationToken: ct);
        Assert.Single(tracker.FailedDownloads);

        var localLibrary = Substitute.For<ILocalLibraryService>();
        localLibrary.GetLocallyAvailableComicsAsync(Arg.Any<CancellationToken>())
            .Returns([new LocalComicContent(ComicId.Create("c1"), "Comics/c1.cbz", new ComicFileInfo("c1.cbz", ComicFormat.Cbz, 4096), DateTimeOffset.UtcNow)]);

        var catalog = Substitute.For<IComicCatalogService>();
        catalog.GetLibraryComicsAsync(Arg.Any<CancellationToken>())
            .Returns([PresentationTestFixtures.CreateComicDetails("c1", "Cosmic #1", isOffline: true)]);

        var dialog = Substitute.For<IDialogService>();
        dialog.ConfirmAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>())
            .Returns(Task.FromResult(true));

        using var vm = new DownloadsViewModel(
            localLibrary,
            catalog,
            tracker,
            Substitute.For<INavigationService>(),
            dialog,
            localization,
            dispatcher);

        await vm.LoadAsync(ct);
        Assert.Single(vm.FailedDownloads);
        Assert.Single(vm.DownloadedComics);

        await vm.RetryDownloadCommand.ExecuteAsync(vm.FailedDownloads[0], ct);
        Assert.Empty(vm.FailedDownloads);

        await vm.RemoveDownloadAsync(vm.DownloadedComics[0], ct);
        Assert.Empty(vm.DownloadedComics);
        await localLibrary.Received(1).RemoveLocalComicContentAsync("c1", Arg.Any<CancellationToken>());
    }
}
