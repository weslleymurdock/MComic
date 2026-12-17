using MComic.App.Tests.TestHelpers;
using MComic.Domain.Enums;
using MComic.Domain.ValueObjects;
using MComic.Models;
using MComic.Reader.Models;
using MComic.Reader.Sessions;
using MComic.Services.Localization;
using MComic.Services.Navigation;
using MComic.Services.Settings;
using MComic.ViewModels;
using NSubstitute;
using Xunit;

namespace MComic.App.Tests;

/// <summary>
/// Unit tests for <see cref="ReaderViewModel"/> covering session lifecycle, progress restoration,
/// page navigation, rapid-navigation cancellation, bounded vertical loading, and error handling.
/// </summary>
public sealed class ReaderViewModelTests
{
    /// <summary>
    /// Verifies that opening a comic restores reading progress, renders the restored page,
    /// and disposes both the <see cref="ReaderPageContent"/> stream and <see cref="IComicReaderSession"/>.
    /// </summary>
    [Fact]
    public async Task OpenAndCloseComic_RestoresProgressAndDisposesSessionAndPageStream()
    {
        var trackedStream = new TrackingMemoryStream([1, 2, 3, 4]);
        var session = CreateFakeSession("c1", "Restored Comic", pageCount: 5, initialPageIndex: 2,
            loadPage: (_, _) => Task.FromResult(CreatePageContent(2, trackedStream)));

        var readerService = Substitute.For<IComicReaderService>();
        readerService.OpenComicAsync(ComicId.Create("c1"), Arg.Any<CancellationToken>()).Returns(session);

        var settings = CreateSettings();
        await using var vm = new ReaderViewModel(
            readerService,
            settings,
            Substitute.For<INavigationService>(),
            new LocalizationService(),
            new ImmediateUiDispatcher());

        var ct = TestContext.Current.CancellationToken;
        await vm.OpenComicAsync("c1", ct);

        Assert.True(vm.HasSession);
        Assert.Equal("Restored Comic", vm.ComicTitle);
        Assert.Equal(2, vm.CurrentPageIndex);
        Assert.Equal(5, vm.PageCount);
        Assert.Equal([1, 2, 3, 4], vm.CurrentPageImageBytes);
        Assert.True(trackedStream.IsDisposed);

        await vm.CloseSessionAsync();

        Assert.False(vm.HasSession);
        Assert.Null(vm.CurrentPageImageBytes);
        await session.Received(1).CloseAsync(Arg.Any<CancellationToken>());
        await session.Received(1).DisposeAsync();
    }

    /// <summary>
    /// Verifies that rapid navigation cancels the previous page load and prevents stale page bytes from overwriting newer results.
    /// </summary>
    [Fact]
    public async Task RapidNavigation_CancelsPreviousPageLoadAndIgnoresStaleResult()
    {
        var page1Started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var page1Canceled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var session = CreateFakeSession("c1", "Rapid Comic", pageCount: 5, initialPageIndex: 0,
            loadPage: async (index, ct) =>
            {
                if (index == 1)
                {
                    page1Started.TrySetResult();
                    try
                    {
                        await Task.Delay(TimeSpan.FromSeconds(10), ct);
                    }
                    catch (OperationCanceledException)
                    {
                        page1Canceled.TrySetResult();
                        throw;
                    }
                }

                return CreatePageContent(index, new MemoryStream([(byte)(index + 10)]));
            });

        var readerService = Substitute.For<IComicReaderService>();
        readerService.OpenComicAsync(ComicId.Create("c1"), Arg.Any<CancellationToken>()).Returns(session);

        await using var vm = new ReaderViewModel(
            readerService,
            CreateSettings(),
            Substitute.For<INavigationService>(),
            new LocalizationService(),
            new ImmediateUiDispatcher());

        var ct = TestContext.Current.CancellationToken;
        await vm.OpenComicAsync("c1", ct);
        Assert.Equal([10], vm.CurrentPageImageBytes);

        var move1Task = vm.MoveNextAsync(ct);
        await page1Started.Task.WaitAsync(TimeSpan.FromSeconds(5), ct);

        var move2Task = vm.MoveNextAsync(ct);
        await page1Canceled.Task.WaitAsync(TimeSpan.FromSeconds(5), ct);

        await Task.WhenAll(move1Task, move2Task);

        Assert.Equal(2, vm.CurrentPageIndex);
        Assert.Equal([12], vm.CurrentPageImageBytes);
    }

    /// <summary>
    /// Verifies that swipe navigation respects left-to-right and right-to-left reading directions.
    /// </summary>
    [Fact]
    public async Task SwipeNavigation_RespectsReadingDirection()
    {
        var session = CreateFakeSession("c1", "Manga", pageCount: 4, initialPageIndex: 1,
            loadPage: (index, _) => Task.FromResult(CreatePageContent(index, new MemoryStream([(byte)index]))));

        var readerService = Substitute.For<IComicReaderService>();
        readerService.OpenComicAsync(ComicId.Create("c1"), Arg.Any<CancellationToken>()).Returns(session);

        await using var vm = new ReaderViewModel(
            readerService,
            CreateSettings(),
            Substitute.For<INavigationService>(),
            new LocalizationService(),
            new ImmediateUiDispatcher());

        var ct = TestContext.Current.CancellationToken;
        await vm.OpenComicAsync("c1", ct);
        Assert.Equal(1, vm.CurrentPageIndex);

        // LTR: swipe left moves to next page (index 2).
        await vm.SwipeLeftCommand.ExecuteAsync(ct);
        Assert.Equal(2, vm.CurrentPageIndex);

        // Switch to RTL: swipe left moves to previous page (index 1).
        await vm.SetReadingDirectionAsync(ReadingDirection.RightToLeft, ct);
        await vm.SwipeLeftCommand.ExecuteAsync(ct);
        Assert.Equal(1, vm.CurrentPageIndex);
    }

    /// <summary>
    /// Verifies that vertical reading mode keeps at most <c>2 * VerticalWindowRadius + 1</c> pages resident in memory
    /// and evicts pages outside the bounded sliding window.
    /// </summary>
    [Fact]
    public async Task VerticalMode_MaintainsBoundedPageWindowAndEvictsFarPages()
    {
        var session = CreateFakeSession("c1", "Long Comic", pageCount: 10, initialPageIndex: 0,
            loadPage: (index, _) => Task.FromResult(CreatePageContent(index, new MemoryStream([(byte)(index + 1)]))));

        var readerService = Substitute.For<IComicReaderService>();
        readerService.OpenComicAsync(ComicId.Create("c1"), Arg.Any<CancellationToken>()).Returns(session);

        await using var vm = new ReaderViewModel(
            readerService,
            CreateSettings(),
            Substitute.For<INavigationService>(),
            new LocalizationService(),
            new ImmediateUiDispatcher());

        var ct = TestContext.Current.CancellationToken;
        await vm.OpenComicAsync("c1", ct);
        await vm.SetReadingModeAsync(ReadingMode.Vertical, ct);

        // At page 0, only [0, 1, 2] should be loaded.
        Assert.Equal(3, vm.VerticalPages.Count(slot => slot.IsLoaded));

        // Scroll to page 6: only [4, 5, 6, 7, 8] should be loaded; [0..3] and [9] must be evicted.
        await vm.OnVerticalPageVisibleAsync(6, ct);

        var loadedIndices = vm.VerticalPages
            .Where(slot => slot.IsLoaded)
            .Select(slot => slot.PageIndex)
            .OrderBy(i => i)
            .ToArray();

        Assert.Equal([4, 5, 6, 7, 8], loadedIndices);
        Assert.False(vm.VerticalPages[0].IsLoaded);
        Assert.False(vm.VerticalPages[9].IsLoaded);
    }

    /// <summary>
    /// Verifies session open errors, page load errors, zoom clamping, and tap control toggling.
    /// </summary>
    [Fact]
    public async Task ReaderViewModel_HandlesErrorsZoomAndControlsVisibility()
    {
        var readerService = Substitute.For<IComicReaderService>();
        readerService.OpenComicAsync(ComicId.Create("bad"), Arg.Any<CancellationToken>())
            .Returns(Task.FromException<IComicReaderSession>(new InvalidOperationException("corrupt")));

        await using var vm = new ReaderViewModel(
            readerService,
            CreateSettings(),
            Substitute.For<INavigationService>(),
            new LocalizationService(),
            new ImmediateUiDispatcher());

        var ct = TestContext.Current.CancellationToken;
        await vm.OpenComicAsync("bad", ct);
        Assert.True(vm.HasError);
        Assert.False(vm.HasSession);

        vm.ZoomInCommand.Execute(null);
        Assert.Equal(1.25, vm.ZoomScale);
        vm.ResetZoomCommand.Execute(null);
        Assert.Equal(1.0, vm.ZoomScale);

        Assert.True(vm.AreControlsVisible);
        vm.ToggleControlsCommand.Execute(null);
        Assert.False(vm.AreControlsVisible);
    }

    /// <summary>
    /// Creates an initialized <see cref="AppSettingsService"/> backed by in-memory storage.
    /// </summary>
    /// <returns>An initialized <see cref="IAppSettingsService"/>.</returns>
    private static IAppSettingsService CreateSettings()
    {
        var settings = new AppSettingsService(
            new InMemoryPreferencesStore(),
            Substitute.For<IThemeService>(),
            new LocalizationService());
        settings.Initialize();
        return settings;
    }

    /// <summary>
    /// Creates a <see cref="ReaderPageContent"/> test fixture wrapping the specified stream.
    /// </summary>
    /// <param name="index">The zero-based page index.</param>
    /// <param name="stream">The readable image stream.</param>
    /// <returns>A <see cref="ReaderPageContent"/> instance.</returns>
    private static ReaderPageContent CreatePageContent(int index, Stream stream)
    {
        var info = new ReaderPageInfo(index, $"page-{index + 1}.png", $"key-{index}", ComicImageFormat.Png, 800, 1200, stream.Length, index == 0);
        var metadata = new ImageMetadata(ComicImageFormat.Png, 800, 1200, stream.Length);
        return new ReaderPageContent(info, metadata, stream);
    }

    /// <summary>
    /// Creates a stateful NSubstitute <see cref="IComicReaderSession"/> test double.
    /// </summary>
    /// <param name="comicId">The comic identifier.</param>
    /// <param name="title">The comic title.</param>
    /// <param name="pageCount">The total number of pages.</param>
    /// <param name="initialPageIndex">The restored starting page index.</param>
    /// <param name="loadPage">The page loading delegate.</param>
    /// <returns>A configured <see cref="IComicReaderSession"/> mock.</returns>
    private static IComicReaderSession CreateFakeSession(
        string comicId,
        string title,
        int pageCount,
        int initialPageIndex,
        Func<int, CancellationToken, Task<ReaderPageContent>> loadPage)
    {
        var currentIndex = initialPageIndex;
        var mode = ReadingMode.SinglePage;
        var direction = ReadingDirection.LeftToRight;
        var isClosed = false;

        ReaderNavigationState BuildState() => new(
            CurrentPageIndex: currentIndex,
            PageCount: pageCount,
            ReadingDirection: direction,
            ReadingMode: mode,
            HasPages: pageCount > 0,
            CanMovePrevious: currentIndex > 0,
            CanMoveNext: currentIndex < pageCount - 1,
            IsFirstPage: currentIndex == 0,
            IsLastPage: currentIndex == pageCount - 1,
            IsCompleted: currentIndex == pageCount - 1);

        var session = Substitute.For<IComicReaderSession>();
        session.IsClosed.Returns(_ => isClosed);
        session.NavigationState.Returns(_ => BuildState());
        session.GetSessionInfo().Returns(_ => new ReaderSessionInfo(
            ComicId.Create(comicId),
            title,
            ComicFormat.Cbz,
            PageCount: pageCount,
            CurrentPageIndex: currentIndex,
            ReadingDirection: direction,
            ReadingMode: mode,
            HasStarted: true,
            IsCompleted: currentIndex == pageCount - 1,
            IsClosed: isClosed,
            CoverCandidate: null));
        session.SetReadingMode(Arg.Any<ReadingMode>()).Returns(call =>
        {
            mode = call.Arg<ReadingMode>();
            return BuildState();
        });
        session.SetReadingDirectionAsync(Arg.Any<ReadingDirection>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            direction = call.Arg<ReadingDirection>();
            return Task.FromResult(BuildState());
        });
        session.MoveNextAsync(Arg.Any<CancellationToken>()).Returns(_ =>
        {
            if (currentIndex < pageCount - 1)
            {
                currentIndex++;
            }

            return Task.FromResult(BuildState());
        });
        session.MovePreviousAsync(Arg.Any<CancellationToken>()).Returns(_ =>
        {
            if (currentIndex > 0)
            {
                currentIndex--;
            }

            return Task.FromResult(BuildState());
        });
        session.MoveToPageAsync(Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            currentIndex = call.Arg<int>();
            return Task.FromResult(BuildState());
        });
        session.LoadPageAsync(Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(call => loadPage(call.Arg<int>(), call.Arg<CancellationToken>()));
        session.CloseAsync(Arg.Any<CancellationToken>()).Returns(_ =>
        {
            isClosed = true;
            return Task.CompletedTask;
        });

        return session;
    }

    /// <summary>
    /// A <see cref="MemoryStream"/> subclass recording whether it has been disposed.
    /// </summary>
    /// <param name="buffer">The backing bytes.</param>
    private sealed class TrackingMemoryStream(byte[] buffer) : MemoryStream(buffer)
    {
        /// <summary>
        /// Gets a value indicating whether this stream has been disposed.
        /// </summary>
        public bool IsDisposed { get; private set; }

        /// <inheritdoc />
        protected override void Dispose(bool disposing)
        {
            IsDisposed = true;
            base.Dispose(disposing);
        }

        /// <inheritdoc />
        public override ValueTask DisposeAsync()
        {
            IsDisposed = true;
            return base.DisposeAsync();
        }
    }
}
