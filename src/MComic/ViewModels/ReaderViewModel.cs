using System.Collections.ObjectModel;
using MComic.Domain.Enums;
using MComic.Domain.ValueObjects;
using MComic.Models;
using MComic.Mvvm;
using MComic.Reader.Models;
using MComic.Reader.Sessions;
using MComic.Services.Interaction;
using MComic.Services.Localization;
using MComic.Services.Navigation;
using MComic.Services.Settings;

namespace MComic.ViewModels;

/// <summary>
/// Presentation ViewModel for the Comic Reader screen, integrating <see cref="IComicReaderService"/>
/// and managing caller-owned <see cref="IComicReaderSession"/> lifecycle, bounded page rendering,
/// rapid-navigation cancellation, zoom/fit controls, and progress restoration.
/// </summary>
/// <param name="readerService">The MComic Reader engine entry-point service.</param>
/// <param name="settingsService">The persisted user preferences service.</param>
/// <param name="navigationService">The Shell navigation service.</param>
/// <param name="localization">The localization service.</param>
/// <param name="uiDispatcher">The UI thread dispatcher.</param>
public sealed class ReaderViewModel(
    IComicReaderService readerService,
    IAppSettingsService settingsService,
    INavigationService navigationService,
    ILocalizationService localization,
    IUiDispatcher uiDispatcher) : ViewModelBase(localization), IAsyncDisposable
{
    /// <summary>
    /// Number of pages kept loaded on each side of the active page in vertical scrolling mode (max 5 pages resident).
    /// </summary>
    public const int VerticalWindowRadius = 2;

    /// <summary>
    /// Minimum permitted zoom scale.
    /// </summary>
    public const double MinZoomScale = 1.0;

    /// <summary>
    /// Maximum permitted zoom scale.
    /// </summary>
    public const double MaxZoomScale = 3.0;

    /// <summary>
    /// Step increment used for zoom-in and zoom-out actions.
    /// </summary>
    public const double ZoomStep = 0.25;

    /// <summary>
    /// Serializes session open and close transitions to prevent duplicate sessions.
    /// </summary>
    private readonly SemaphoreSlim _sessionGate = new(1, 1);

    /// <summary>
    /// Guards creation and cancellation of the active page-load cancellation token source.
    /// </summary>
    private readonly object _pageLoadSync = new();

    /// <summary>
    /// The caller-owned active reader session.
    /// </summary>
    private IComicReaderSession? _session;

    /// <summary>
    /// Cancellation token source canceled whenever a newer page load starts or the session closes.
    /// </summary>
    private CancellationTokenSource? _pageLoadCts;

    /// <summary>
    /// Monotonically increasing sequence number preventing stale page loads from overwriting newer navigation results.
    /// </summary>
    private long _loadSequence;

    /// <summary>
    /// Backing field for <see cref="ComicTitle"/>.
    /// </summary>
    private string _comicTitle = string.Empty;

    /// <summary>
    /// Backing field for <see cref="CurrentPageIndex"/>.
    /// </summary>
    private int _currentPageIndex;

    /// <summary>
    /// Backing field for <see cref="PageCount"/>.
    /// </summary>
    private int _pageCount;

    /// <summary>
    /// Backing field for <see cref="CanMovePrevious"/>.
    /// </summary>
    private bool _canMovePrevious;

    /// <summary>
    /// Backing field for <see cref="CanMoveNext"/>.
    /// </summary>
    private bool _canMoveNext;

    /// <summary>
    /// Backing field for <see cref="CurrentPageImageBytes"/>.
    /// </summary>
    private byte[]? _currentPageImageBytes;

    /// <summary>
    /// Backing field for <see cref="IsLoadingPage"/>.
    /// </summary>
    private bool _isLoadingPage;

    /// <summary>
    /// Backing field for <see cref="PageErrorMessage"/>.
    /// </summary>
    private string? _pageErrorMessage;

    /// <summary>
    /// Backing field for <see cref="AreControlsVisible"/>.
    /// </summary>
    private bool _areControlsVisible = true;

    /// <summary>
    /// Backing field for <see cref="ReadingMode"/>.
    /// </summary>
    private ReadingMode _readingMode = ReadingMode.SinglePage;

    /// <summary>
    /// Backing field for <see cref="ReadingDirection"/>.
    /// </summary>
    private ReadingDirection _readingDirection = ReadingDirection.LeftToRight;

    /// <summary>
    /// Backing field for <see cref="FitMode"/>.
    /// </summary>
    private ReaderFitMode _fitMode = ReaderFitMode.FitWidth;

    /// <summary>
    /// Backing field for <see cref="ZoomScale"/>.
    /// </summary>
    private double _zoomScale = 1.0;

    /// <summary>
    /// Backing field for <see cref="HasSession"/>.
    /// </summary>
    private bool _hasSession;

    /// <summary>
    /// Tracks whether this ViewModel has been permanently disposed (<c>0</c> = active, <c>1</c> = disposed).
    /// </summary>
    private int _disposed;

    /// <summary>
    /// Gets the bounded page slots used when <see cref="IsVerticalMode"/> is active.
    /// </summary>
    public ObservableCollection<ReaderPageSlot> VerticalPages { get; } = [];

    /// <summary>
    /// Gets a value indicating whether a reader session is currently active.
    /// </summary>
    public bool HasSession
    {
        get => _hasSession;
        private set => SetProperty(ref _hasSession, value);
    }

    /// <summary>
    /// Gets the currently opened comic identifier, or <see langword="null"/> when no session is open.
    /// </summary>
    public string? ActiveComicId { get; private set; }

    /// <summary>
    /// Gets the display title of the currently opened comic.
    /// </summary>
    public string ComicTitle
    {
        get => _comicTitle;
        private set => SetProperty(ref _comicTitle, value);
    }

    /// <summary>
    /// Gets the zero-based index of the current page.
    /// </summary>
    public int CurrentPageIndex
    {
        get => _currentPageIndex;
        private set
        {
            if (SetProperty(ref _currentPageIndex, value))
            {
                OnPropertyChanged(nameof(DisplayPageNumber));
                OnPropertyChanged(nameof(PageIndicatorText));
                OnPropertyChanged(nameof(PageAccessibilityLabel));
                OnPropertyChanged(nameof(ProgressRatio));
            }
        }
    }

    /// <summary>
    /// Gets the one-based display page number.
    /// </summary>
    public int DisplayPageNumber => _pageCount > 0 ? _currentPageIndex + 1 : 0;

    /// <summary>
    /// Gets the total number of pages in the active comic.
    /// </summary>
    public int PageCount
    {
        get => _pageCount;
        private set
        {
            if (SetProperty(ref _pageCount, value))
            {
                OnPropertyChanged(nameof(DisplayPageNumber));
                OnPropertyChanged(nameof(PageIndicatorText));
                OnPropertyChanged(nameof(PageAccessibilityLabel));
                OnPropertyChanged(nameof(ProgressRatio));
                OnPropertyChanged(nameof(SliderMaximum));
                OnPropertyChanged(nameof(HasPages));
            }
        }
    }

    /// <summary>
    /// Gets a value indicating whether the active comic contains at least one page.
    /// </summary>
    public bool HasPages => _pageCount > 0;

    /// <summary>
    /// Gets the safe upper bound for the page-scrubber slider.
    /// </summary>
    public double SliderMaximum => Math.Max(1, _pageCount - 1);

    /// <summary>
    /// Gets the localized page position indicator text.
    /// </summary>
    public string PageIndicatorText => _pageCount > 0
        ? Strings.Format("Reader_PageIndicator", DisplayPageNumber, _pageCount)
        : Strings.GetString("Reader_EmptyComic");

    /// <summary>
    /// Gets the localized accessibility description for the active comic page.
    /// </summary>
    public string PageAccessibilityLabel => _pageCount > 0
        ? Strings.Format("Reader_PageAccessibility", DisplayPageNumber, _pageCount)
        : Strings.GetString("Reader_EmptyComic");

    /// <summary>
    /// Gets the normalized reading progress (<c>0.0</c> to <c>1.0</c>).
    /// </summary>
    public double ProgressRatio => _pageCount > 0
        ? Math.Clamp((_currentPageIndex + 1) / (double)_pageCount, 0.0, 1.0)
        : 0.0;

    /// <summary>
    /// Gets a value indicating whether moving to the previous page is currently allowed.
    /// </summary>
    public bool CanMovePrevious
    {
        get => _canMovePrevious;
        private set
        {
            if (SetProperty(ref _canMovePrevious, value))
            {
                PreviousPageCommand.RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>
    /// Gets a value indicating whether moving to the next page is currently allowed.
    /// </summary>
    public bool CanMoveNext
    {
        get => _canMoveNext;
        private set
        {
            if (SetProperty(ref _canMoveNext, value))
            {
                NextPageCommand.RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>
    /// Gets the image bytes of the currently rendered page in single-page or horizontal mode.
    /// </summary>
    public byte[]? CurrentPageImageBytes
    {
        get => _currentPageImageBytes;
        private set => SetProperty(ref _currentPageImageBytes, value);
    }

    /// <summary>
    /// Gets a value indicating whether a page image is currently loading.
    /// </summary>
    public bool IsLoadingPage
    {
        get => _isLoadingPage;
        private set => SetProperty(ref _isLoadingPage, value);
    }

    /// <summary>
    /// Gets the localized error message for a failed individual page load, if any.
    /// </summary>
    public string? PageErrorMessage
    {
        get => _pageErrorMessage;
        private set
        {
            if (SetProperty(ref _pageErrorMessage, value))
            {
                OnPropertyChanged(nameof(HasPageError));
            }
        }
    }

    /// <summary>
    /// Gets a value indicating whether the current page failed to load.
    /// </summary>
    public bool HasPageError => !string.IsNullOrWhiteSpace(_pageErrorMessage);

    /// <summary>
    /// Gets or sets a value indicating whether the overlay reader controls are visible.
    /// </summary>
    public bool AreControlsVisible
    {
        get => _areControlsVisible;
        set => SetProperty(ref _areControlsVisible, value);
    }

    /// <summary>
    /// Gets the active logical reading mode.
    /// </summary>
    public ReadingMode ReadingMode
    {
        get => _readingMode;
        private set
        {
            if (SetProperty(ref _readingMode, value))
            {
                OnPropertyChanged(nameof(IsVerticalMode));
                OnPropertyChanged(nameof(IsSingleOrHorizontalMode));
            }
        }
    }

    /// <summary>
    /// Gets a value indicating whether vertical scrolling mode is active.
    /// </summary>
    public bool IsVerticalMode => _readingMode == ReadingMode.Vertical;

    /// <summary>
    /// Gets a value indicating whether single-page or horizontal mode is active.
    /// </summary>
    public bool IsSingleOrHorizontalMode => _readingMode != ReadingMode.Vertical;

    /// <summary>
    /// Gets the active reading direction.
    /// </summary>
    public ReadingDirection ReadingDirection
    {
        get => _readingDirection;
        private set
        {
            if (SetProperty(ref _readingDirection, value))
            {
                OnPropertyChanged(nameof(IsRightToLeft));
                OnPropertyChanged(nameof(ReadingDirectionLabel));
            }
        }
    }

    /// <summary>
    /// Gets a value indicating whether right-to-left reading is active.
    /// </summary>
    public bool IsRightToLeft => _readingDirection == ReadingDirection.RightToLeft;

    /// <summary>
    /// Gets the localized label describing the active reading direction.
    /// </summary>
    public string ReadingDirectionLabel => IsRightToLeft
        ? Strings.GetString("Reader_DirectionRtl")
        : Strings.GetString("Reader_DirectionLtr");

    /// <summary>
    /// Gets the active viewport fit mode.
    /// </summary>
    public ReaderFitMode FitMode
    {
        get => _fitMode;
        private set => SetProperty(ref _fitMode, value);
    }

    /// <summary>
    /// Gets the current zoom scale factor (<c>1.0</c> to <c>3.0</c>).
    /// </summary>
    public double ZoomScale
    {
        get => _zoomScale;
        private set
        {
            if (SetProperty(ref _zoomScale, value))
            {
                OnPropertyChanged(nameof(ZoomPercentLabel));
            }
        }
    }

    /// <summary>
    /// Gets the formatted zoom percentage label.
    /// </summary>
    public string ZoomPercentLabel => Strings.Format("Reader_ZoomLevel", _zoomScale * 100.0);

    /// <summary>
    /// Gets the command that navigates to the next logical page.
    /// </summary>
    public AsyncRelayCommand NextPageCommand =>
        field ??= new AsyncRelayCommand(MoveNextAsync, () => CanMoveNext, allowConcurrentExecution: true);

    /// <summary>
    /// Gets the command that navigates to the previous logical page.
    /// </summary>
    public AsyncRelayCommand PreviousPageCommand =>
        field ??= new AsyncRelayCommand(MovePreviousAsync, () => CanMovePrevious, allowConcurrentExecution: true);

    /// <summary>
    /// Gets the command that handles a left swipe gesture respecting <see cref="ReadingDirection"/>.
    /// </summary>
    public AsyncRelayCommand SwipeLeftCommand =>
        field ??= new AsyncRelayCommand(
            ct => IsRightToLeft ? MovePreviousAsync(ct) : MoveNextAsync(ct),
            allowConcurrentExecution: true);

    /// <summary>
    /// Gets the command that handles a right swipe gesture respecting <see cref="ReadingDirection"/>.
    /// </summary>
    public AsyncRelayCommand SwipeRightCommand =>
        field ??= new AsyncRelayCommand(
            ct => IsRightToLeft ? MoveNextAsync(ct) : MovePreviousAsync(ct),
            allowConcurrentExecution: true);

    /// <summary>
    /// Gets the command that toggles overlay controls visibility.
    /// </summary>
    public RelayCommand ToggleControlsCommand =>
        field ??= new RelayCommand(() =>
        {
            if (settingsService.Current.HideControlsOnTap || !AreControlsVisible)
            {
                AreControlsVisible = !AreControlsVisible;
            }
        });

    /// <summary>
    /// Gets the command that changes the reading mode.
    /// </summary>
    public AsyncRelayCommand<string> SetReadingModeCommand =>
        field ??= new AsyncRelayCommand<string>(SetReadingModeByNameAsync);

    /// <summary>
    /// Gets the command that toggles between left-to-right and right-to-left reading directions.
    /// </summary>
    public AsyncRelayCommand ToggleReadingDirectionCommand =>
        field ??= new AsyncRelayCommand(ToggleReadingDirectionAsync);

    /// <summary>
    /// Gets the command that changes the page fit mode.
    /// </summary>
    public RelayCommand<string> SetFitModeCommand =>
        field ??= new RelayCommand<string>(SetFitModeByName);

    /// <summary>
    /// Gets the command that increases the zoom scale.
    /// </summary>
    public RelayCommand ZoomInCommand =>
        field ??= new RelayCommand(() => ZoomScale = Math.Min(MaxZoomScale, Math.Round(ZoomScale + ZoomStep, 2)));

    /// <summary>
    /// Gets the command that decreases the zoom scale.
    /// </summary>
    public RelayCommand ZoomOutCommand =>
        field ??= new RelayCommand(() => ZoomScale = Math.Max(MinZoomScale, Math.Round(ZoomScale - ZoomStep, 2)));

    /// <summary>
    /// Gets the command that resets zoom back to <c>100%</c>.
    /// </summary>
    public RelayCommand ResetZoomCommand =>
        field ??= new RelayCommand(() => ZoomScale = MinZoomScale);

    /// <summary>
    /// Gets the command that retries loading the current page after a page-load error.
    /// </summary>
    public AsyncRelayCommand RetryCurrentPageCommand =>
        field ??= new AsyncRelayCommand(ReloadCurrentPageAsync);

    /// <summary>
    /// Gets the command that closes the reader session and navigates back.
    /// </summary>
    public AsyncRelayCommand CloseReaderCommand =>
        field ??= new AsyncRelayCommand(CloseAndGoBackAsync);

    /// <summary>
    /// Opens a reader session for the specified comic identifier, restoring reading progress
    /// and disposing any previous session first to avoid duplicate sessions or leaked resources.
    /// </summary>
    /// <param name="comicId">The unique comic identifier.</param>
    /// <param name="cancellationToken">The token used to cancel opening the session.</param>
    /// <returns>A task representing the asynchronous open operation.</returns>
    public async Task OpenComicAsync(string comicId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(comicId))
        {
            ErrorMessage = Strings.GetString("Reader_ErrorOpenSession");
            return;
        }

        await _sessionGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_session is not null &&
                !_session.IsClosed &&
                string.Equals(ActiveComicId, comicId, StringComparison.Ordinal))
            {
                return;
            }

            await CloseSessionCoreAsync().ConfigureAwait(false);

            uiDispatcher.Dispatch(() =>
            {
                IsBusy = true;
                ClearError();
                PageErrorMessage = null;
                CurrentPageImageBytes = null;
                ZoomScale = MinZoomScale;
            });

            var session = await readerService.OpenComicAsync(ComicId.Create(comicId), cancellationToken)
                .ConfigureAwait(false);

            var prefs = settingsService.Current;
            var modeState = session.SetReadingMode(prefs.DefaultReadingMode);
            var info = session.GetSessionInfo();

            _session = session;
            ActiveComicId = comicId;

            uiDispatcher.Dispatch(() =>
            {
                HasSession = true;
                ComicTitle = info.Title;
                FitMode = prefs.DefaultFitMode;
                ApplyNavigationState(modeState);
                RebuildVerticalSlots(modeState.PageCount);
            });

            if (modeState.HasPages)
            {
                await LoadForActiveModeAsync(modeState.CurrentPageIndex, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                uiDispatcher.Dispatch(() => ErrorMessage = Strings.GetString("Reader_EmptyComic"));
            }
        }
        catch (OperationCanceledException)
        {
            // Ignore expected cancellation.
        }
        catch (Exception)
        {
            await CloseSessionCoreAsync().ConfigureAwait(false);
            uiDispatcher.Dispatch(() => ErrorMessage = Strings.GetString("Reader_ErrorOpenSession"));
        }
        finally
        {
            uiDispatcher.Dispatch(() => IsBusy = false);
            _sessionGate.Release();
        }
    }

    /// <summary>
    /// Navigates to the next page in the active session and renders it.
    /// </summary>
    /// <param name="cancellationToken">The token used to cancel navigation.</param>
    /// <returns>A task representing the navigation and page load.</returns>
    public async Task MoveNextAsync(CancellationToken cancellationToken = default)
    {
        var session = _session;
        if (session is null || session.IsClosed)
        {
            return;
        }

        try
        {
            var nextState = await session.MoveNextAsync(cancellationToken).ConfigureAwait(false);
            uiDispatcher.Dispatch(() => ApplyNavigationState(nextState));
            await LoadForActiveModeAsync(nextState.CurrentPageIndex, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Expected during rapid navigation or session close.
        }
        catch (Exception)
        {
            uiDispatcher.Dispatch(() => PageErrorMessage = Strings.GetString("Reader_ErrorLoadPage"));
        }
    }

    /// <summary>
    /// Navigates to the previous page in the active session and renders it.
    /// </summary>
    /// <param name="cancellationToken">The token used to cancel navigation.</param>
    /// <returns>A task representing the navigation and page load.</returns>
    public async Task MovePreviousAsync(CancellationToken cancellationToken = default)
    {
        var session = _session;
        if (session is null || session.IsClosed)
        {
            return;
        }

        try
        {
            var prevState = await session.MovePreviousAsync(cancellationToken).ConfigureAwait(false);
            uiDispatcher.Dispatch(() => ApplyNavigationState(prevState));
            await LoadForActiveModeAsync(prevState.CurrentPageIndex, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Expected during rapid navigation or session close.
        }
        catch (Exception)
        {
            uiDispatcher.Dispatch(() => PageErrorMessage = Strings.GetString("Reader_ErrorLoadPage"));
        }
    }

    /// <summary>
    /// Navigates directly to a specific zero-based page index.
    /// </summary>
    /// <param name="pageIndex">The target zero-based page index.</param>
    /// <param name="cancellationToken">The token used to cancel navigation.</param>
    /// <returns>A task representing the navigation and page load.</returns>
    public async Task MoveToPageAsync(int pageIndex, CancellationToken cancellationToken = default)
    {
        var session = _session;
        if (session is null || session.IsClosed || pageIndex < 0 || pageIndex >= PageCount)
        {
            return;
        }

        try
        {
            var state = await session.MoveToPageAsync(pageIndex, cancellationToken).ConfigureAwait(false);
            uiDispatcher.Dispatch(() => ApplyNavigationState(state));
            await LoadForActiveModeAsync(state.CurrentPageIndex, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Expected during rapid navigation.
        }
        catch (Exception)
        {
            uiDispatcher.Dispatch(() => PageErrorMessage = Strings.GetString("Reader_ErrorLoadPage"));
        }
    }

    /// <summary>
    /// Updates the reading mode on the active session while preserving the current page index.
    /// </summary>
    /// <param name="mode">The new reading mode.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task representing the mode switch and page refresh.</returns>
    public async Task SetReadingModeAsync(ReadingMode mode, CancellationToken cancellationToken = default)
    {
        var session = _session;
        if (session is null || session.IsClosed)
        {
            uiDispatcher.Dispatch(() => ReadingMode = mode);
            return;
        }

        var state = session.SetReadingMode(mode);
        uiDispatcher.Dispatch(() =>
        {
            ApplyNavigationState(state);
            if (mode != ReadingMode.Vertical)
            {
                ClearAllVerticalSlotImages();
            }
        });

        await LoadForActiveModeAsync(state.CurrentPageIndex, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Updates the reading direction on the active session and persists the change.
    /// </summary>
    /// <param name="direction">The new reading direction.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task representing the update operation.</returns>
    public async Task SetReadingDirectionAsync(ReadingDirection direction, CancellationToken cancellationToken = default)
    {
        var session = _session;
        if (session is null || session.IsClosed)
        {
            uiDispatcher.Dispatch(() => ReadingDirection = direction);
            return;
        }

        var state = await session.SetReadingDirectionAsync(direction, cancellationToken).ConfigureAwait(false);
        uiDispatcher.Dispatch(() => ApplyNavigationState(state));
    }

    /// <summary>
    /// Updates the active vertical page index when the user scrolls in vertical mode,
    /// keeping only pages within <see cref="VerticalWindowRadius"/> loaded in memory.
    /// </summary>
    /// <param name="visiblePageIndex">The zero-based index of the visible page.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task representing the bounded window update.</returns>
    public async Task OnVerticalPageVisibleAsync(int visiblePageIndex, CancellationToken cancellationToken = default)
    {
        var session = _session;
        if (session is null || session.IsClosed || !IsVerticalMode || visiblePageIndex < 0 || visiblePageIndex >= PageCount)
        {
            return;
        }

        if (visiblePageIndex != CurrentPageIndex)
        {
            var state = await session.MoveToPageAsync(visiblePageIndex, cancellationToken).ConfigureAwait(false);
            uiDispatcher.Dispatch(() => ApplyNavigationState(state));
        }

        await LoadVerticalWindowAsync(visiblePageIndex, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Flushes reading progress safely when the application is suspended or backgrounded.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task representing the progress save operation.</returns>
    public async Task SaveProgressOnSuspendAsync(CancellationToken cancellationToken = default)
    {
        var session = _session;
        if (session is null || session.IsClosed)
        {
            return;
        }

        try
        {
            await session.SaveProgressAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            // Do not crash application suspension on transient persistence failures.
        }
    }

    /// <summary>
    /// Cancels pending page loads, flushes progress, and disposes the active reader session.
    /// </summary>
    /// <returns>A task representing the close and disposal operation.</returns>
    public async Task CloseSessionAsync()
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        await _sessionGate.WaitAsync().ConfigureAwait(false);
        try
        {
            await CloseSessionCoreAsync().ConfigureAwait(false);
        }
        finally
        {
            _sessionGate.Release();
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        await _sessionGate.WaitAsync().ConfigureAwait(false);
        try
        {
            await CloseSessionCoreAsync().ConfigureAwait(false);
        }
        finally
        {
            _sessionGate.Release();
            _sessionGate.Dispose();
        }
    }

    /// <summary>
    /// Loads either the single active page or the bounded vertical window depending on <see cref="ReadingMode"/>.
    /// </summary>
    /// <param name="pageIndex">The target zero-based page index.</param>
    /// <param name="cancellationToken">An external cancellation token.</param>
    /// <returns>A task representing the page load operation.</returns>
    private Task LoadForActiveModeAsync(int pageIndex, CancellationToken cancellationToken)
    {
        return IsVerticalMode
            ? LoadVerticalWindowAsync(pageIndex, cancellationToken)
            : LoadSinglePageAsync(pageIndex, cancellationToken);
    }

    /// <summary>
    /// Loads a single page for SinglePage or Horizontal mode, canceling any prior in-flight load,
    /// discarding stale results, and disposing <see cref="ReaderPageContent"/> immediately after copying bytes.
    /// </summary>
    /// <param name="pageIndex">The zero-based page index to load.</param>
    /// <param name="externalToken">An external cancellation token.</param>
    /// <returns>A task representing the page load operation.</returns>
    private async Task LoadSinglePageAsync(int pageIndex, CancellationToken externalToken)
    {
        var session = _session;
        if (session is null || session.IsClosed)
        {
            return;
        }

        var (sequence, token) = BeginNewPageLoad(externalToken);

        uiDispatcher.Dispatch(() =>
        {
            IsLoadingPage = true;
            PageErrorMessage = null;
        });

        try
        {
            var bytes = await ReadPageBytesAndDisposeLeaseAsync(session, pageIndex, token)
                .ConfigureAwait(false);

            if (token.IsCancellationRequested || sequence != Volatile.Read(ref _loadSequence))
            {
                return;
            }

            uiDispatcher.Dispatch(() =>
            {
                if (sequence == Volatile.Read(ref _loadSequence))
                {
                    CurrentPageImageBytes = bytes;
                    PageErrorMessage = null;
                }
            });
        }
        catch (OperationCanceledException)
        {
            // Rapid navigation canceled this superseded load.
        }
        catch (Exception)
        {
            if (sequence == Volatile.Read(ref _loadSequence))
            {
                uiDispatcher.Dispatch(() =>
                {
                    CurrentPageImageBytes = null;
                    PageErrorMessage = Strings.GetString("Reader_ErrorLoadPage");
                });
            }
        }
        finally
        {
            if (sequence == Volatile.Read(ref _loadSequence))
            {
                uiDispatcher.Dispatch(() => IsLoadingPage = false);
            }
        }
    }

    /// <summary>
    /// Loads pages within <c>[centerIndex - VerticalWindowRadius, centerIndex + VerticalWindowRadius]</c>
    /// and evicts image bytes from all slots outside that bounded window.
    /// </summary>
    /// <param name="centerIndex">The active zero-based page index.</param>
    /// <param name="externalToken">An external cancellation token.</param>
    /// <returns>A task representing the window update.</returns>
    private async Task LoadVerticalWindowAsync(int centerIndex, CancellationToken externalToken)
    {
        var session = _session;
        if (session is null || session.IsClosed || VerticalPages.Count == 0)
        {
            return;
        }

        var (sequence, token) = BeginNewPageLoad(externalToken);

        var minIndex = Math.Max(0, centerIndex - VerticalWindowRadius);
        var maxIndex = Math.Min(VerticalPages.Count - 1, centerIndex + VerticalWindowRadius);

        // Evict out-of-window slots immediately so memory stays strictly bounded.
        uiDispatcher.Dispatch(() =>
        {
            for (var i = 0; i < VerticalPages.Count; i++)
            {
                if (i < minIndex || i > maxIndex)
                {
                    VerticalPages[i].ClearImage();
                }
            }
        });

        // Load center page first, then neighbors within the bounded window.
        var loadOrder = Enumerable.Range(minIndex, maxIndex - minIndex + 1)
            .OrderBy(index => Math.Abs(index - centerIndex))
            .ToList();

        foreach (var index in loadOrder)
        {
            if (token.IsCancellationRequested || sequence != Volatile.Read(ref _loadSequence))
            {
                return;
            }

            var slot = VerticalPages[index];
            if (slot.IsLoaded)
            {
                continue;
            }

            uiDispatcher.Dispatch(() =>
            {
                slot.IsLoading = true;
                slot.HasError = false;
            });

            try
            {
                var bytes = await ReadPageBytesAndDisposeLeaseAsync(session, index, token)
                    .ConfigureAwait(false);

                if (token.IsCancellationRequested || sequence != Volatile.Read(ref _loadSequence))
                {
                    return;
                }

                uiDispatcher.Dispatch(() =>
                {
                    slot.ImageBytes = bytes;
                    slot.IsLoading = false;
                    slot.HasError = false;
                });
            }
            catch (OperationCanceledException)
            {
                uiDispatcher.Dispatch(() => slot.IsLoading = false);
                return;
            }
            catch (Exception)
            {
                uiDispatcher.Dispatch(() =>
                {
                    slot.IsLoading = false;
                    slot.HasError = true;
                });
            }
        }
    }

    /// <summary>
    /// Loads a page from <see cref="IComicReaderSession"/>, reads its image bytes into memory,
    /// and immediately disposes the <see cref="ReaderPageContent"/> handle so file streams and
    /// active cache leases are never retained.
    /// </summary>
    /// <param name="session">The active reader session.</param>
    /// <param name="pageIndex">The zero-based page index.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The raw image bytes for the requested page.</returns>
    private static async Task<byte[]> ReadPageBytesAndDisposeLeaseAsync(
        IComicReaderSession session,
        int pageIndex,
        CancellationToken cancellationToken)
    {
        await using var pageContent = await session.LoadPageAsync(pageIndex, cancellationToken)
            .ConfigureAwait(false);
        using var memoryStream = new MemoryStream(
            pageContent.Metadata.SizeBytes is > 0 and <= int.MaxValue
                ? (int)pageContent.Metadata.SizeBytes
                : 0);

        await pageContent.Content.CopyToAsync(memoryStream, cancellationToken).ConfigureAwait(false);
        return memoryStream.ToArray();
    }

    /// <summary>
    /// Cancels any previous in-flight page load and creates a new linked cancellation token and sequence number.
    /// </summary>
    /// <param name="externalToken">An external cancellation token.</param>
    /// <returns>The new monotonic load sequence and linked cancellation token.</returns>
    private (long Sequence, CancellationToken Token) BeginNewPageLoad(CancellationToken externalToken)
    {
        lock (_pageLoadSync)
        {
            CancelPendingPageLoadCore();
            _pageLoadCts = CancellationTokenSource.CreateLinkedTokenSource(externalToken);
            var sequence = Interlocked.Increment(ref _loadSequence);
            return (sequence, _pageLoadCts.Token);
        }
    }

    /// <summary>
    /// Cancels and disposes the active page-load cancellation token source (caller must hold <see cref="_pageLoadSync"/>).
    /// </summary>
    private void CancelPendingPageLoadCore()
    {
        if (_pageLoadCts is not null)
        {
            try
            {
                _pageLoadCts.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // Already disposed.
            }

            _pageLoadCts.Dispose();
            _pageLoadCts = null;
        }
    }

    /// <summary>
    /// Closes and disposes the active session and releases all in-memory page buffers (caller must hold <see cref="_sessionGate"/>).
    /// </summary>
    /// <returns>A task representing session closure.</returns>
    private async Task CloseSessionCoreAsync()
    {
        lock (_pageLoadSync)
        {
            Interlocked.Increment(ref _loadSequence);
            CancelPendingPageLoadCore();
        }

        var session = _session;
        _session = null;
        ActiveComicId = null;

        if (session is not null)
        {
            try
            {
                await session.CloseAsync().ConfigureAwait(false);
            }
            finally
            {
                await session.DisposeAsync().ConfigureAwait(false);
            }
        }

        uiDispatcher.Dispatch(() =>
        {
            HasSession = false;
            CurrentPageImageBytes = null;
            IsLoadingPage = false;
            ClearAllVerticalSlotImages();
            VerticalPages.Clear();
        });
    }

    /// <summary>
    /// Applies a <see cref="ReaderNavigationState"/> snapshot to observable ViewModel properties.
    /// </summary>
    /// <param name="state">The navigation state snapshot.</param>
    private void ApplyNavigationState(ReaderNavigationState state)
    {
        PageCount = state.PageCount;
        CurrentPageIndex = state.CurrentPageIndex;
        CanMovePrevious = state.CanMovePrevious;
        CanMoveNext = state.CanMoveNext;
        ReadingMode = state.ReadingMode;
        ReadingDirection = state.ReadingDirection;
    }

    /// <summary>
    /// Rebuilds the vertical page slot descriptors without loading any image bytes.
    /// </summary>
    /// <param name="pageCount">The total number of pages.</param>
    private void RebuildVerticalSlots(int pageCount)
    {
        ClearAllVerticalSlotImages();
        VerticalPages.Clear();
        for (var i = 0; i < pageCount; i++)
        {
            VerticalPages.Add(new ReaderPageSlot(i, i + 1));
        }
    }

    /// <summary>
    /// Clears all loaded image bytes from vertical page slots.
    /// </summary>
    private void ClearAllVerticalSlotImages()
    {
        foreach (var slot in VerticalPages)
        {
            slot.ClearImage();
        }
    }

    /// <summary>
    /// Switches the reading mode from a string command parameter.
    /// </summary>
    /// <param name="modeName">The enum name of <see cref="ReadingMode"/>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task representing the mode update.</returns>
    private Task SetReadingModeByNameAsync(string? modeName, CancellationToken cancellationToken)
    {
        return Enum.TryParse<ReadingMode>(modeName, ignoreCase: true, out var mode)
            ? SetReadingModeAsync(mode, cancellationToken)
            : Task.CompletedTask;
    }

    /// <summary>
    /// Toggles between left-to-right and right-to-left reading directions.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task representing the direction update.</returns>
    private Task ToggleReadingDirectionAsync(CancellationToken cancellationToken)
    {
        var next = IsRightToLeft ? ReadingDirection.LeftToRight : ReadingDirection.RightToLeft;
        return SetReadingDirectionAsync(next, cancellationToken);
    }

    /// <summary>
    /// Updates the page fit mode from a string command parameter.
    /// </summary>
    /// <param name="fitName">The enum name of <see cref="ReaderFitMode"/>.</param>
    private void SetFitModeByName(string? fitName)
    {
        if (Enum.TryParse<ReaderFitMode>(fitName, ignoreCase: true, out var fit))
        {
            FitMode = fit;
        }
    }

    /// <summary>
    /// Retries loading the current page.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task representing the retry operation.</returns>
    private Task ReloadCurrentPageAsync(CancellationToken cancellationToken)
    {
        return LoadForActiveModeAsync(CurrentPageIndex, cancellationToken);
    }

    /// <summary>
    /// Disposes the active reader session and navigates back.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task representing close and navigation.</returns>
    private async Task CloseAndGoBackAsync(CancellationToken cancellationToken)
    {
        await CloseSessionAsync().ConfigureAwait(false);
        await navigationService.GoBackAsync(cancellationToken).ConfigureAwait(false);
    }
}
