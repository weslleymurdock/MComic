using MComic.Application.Abstractions.Common;
using MComic.Application.Contracts;
using MComic.Application.Services;
using MComic.Domain.Enums;
using MComic.Reader.Exceptions;
using MComic.Reader.Imaging;
using MComic.Reader.Models;
using MComic.Reader.Navigation;
using MComic.Reader.Sources;
using Microsoft.Extensions.Logging;

namespace MComic.Reader.Sessions;

/// <summary>
/// Default implementation of <see cref="IComicReaderSession"/> coordinating an <see cref="IComicContentSource"/>,
/// <see cref="IReaderNavigator"/>, image validation, bounded prefetching, and debounced reading progress persistence.
/// </summary>
/// <param name="source">The opened comic content source owned by this session.</param>
/// <param name="navigator">The UI-independent page navigator.</param>
/// <param name="imageInspector">The binary image header metadata inspector.</param>
/// <param name="readingProgressService">The application service used to persist reading progress.</param>
/// <param name="dateTimeProvider">The clock provider used for progress debounce intervals.</param>
/// <param name="options">The reader options snapshot governing prefetching and persistence throttling.</param>
/// <param name="persistProgress">Whether reading progress should be persisted for this comic.</param>
/// <param name="logger">The logger for reader diagnostics.</param>
internal sealed class ComicReaderSession(
    IComicContentSource source,
    IReaderNavigator navigator,
    IImageMetadataInspector imageInspector,
    IReadingProgressService readingProgressService,
    IDateTimeProvider dateTimeProvider,
    ReaderOptions options,
    bool persistProgress,
    ILogger logger) : IComicReaderSession
{
    /// <summary>
    /// Mutable array of page descriptors enriched lazily with validated dimensions as pages are inspected.
    /// </summary>
    private readonly ReaderPageInfo[] _pages = [.. source.Pages];

    /// <summary>
    /// Synchronizes lazy enrichment of <see cref="_pages"/> metadata.
    /// </summary>
    private readonly Lock _pageMetadataGate = new();

    /// <summary>
    /// Synchronizes reading progress persistence writes and dirty-state tracking.
    /// </summary>
    private readonly SemaphoreSlim _progressGate = new(1, 1);

    /// <summary>
    /// Session-scoped cancellation token source cancelled when the session closes or disposes.
    /// </summary>
    private readonly CancellationTokenSource _sessionCts = new();

    /// <summary>
    /// Synchronizes bounded background prefetch task replacement and cancellation.
    /// </summary>
    private readonly Lock _prefetchGate = new();

    /// <summary>
    /// Cancellation token source for the currently active prefetch window.
    /// </summary>
    private CancellationTokenSource? _activePrefetchCts;

    /// <summary>
    /// Reference to the currently active background prefetch task, if any.
    /// </summary>
    private Task _activePrefetchTask = Task.CompletedTask;

    /// <summary>
    /// Tracks whether this session has been closed or disposed (<c>0</c> = open, <c>1</c> = closed).
    /// </summary>
    private int _closed;

    /// <summary>
    /// Indicates whether navigation or reading direction changes have not yet been flushed to persistence.
    /// </summary>
    private bool _isProgressDirty;

    /// <summary>
    /// Timestamp of the last successful progress write.
    /// </summary>
    private DateTimeOffset? _lastPersistedAtUtc;

    /// <summary>
    /// Last persisted zero-based page index.
    /// </summary>
    private int? _lastPersistedPageIndex;

    /// <summary>
    /// Last persisted reading direction.
    /// </summary>
    private ReadingDirection? _lastPersistedDirection;

    /// <inheritdoc />
    public ReaderNavigationState NavigationState => navigator.CurrentState;

    /// <inheritdoc />
    public IReadOnlyList<ReaderPageInfo> Pages
    {
        get
        {
            lock (_pageMetadataGate)
            {
                return _pages.ToArray();
            }
        }
    }

    /// <inheritdoc />
    public ReaderPageInfo? CoverCandidate => source.CoverCandidate;

    /// <inheritdoc />
    public bool IsClosed => Volatile.Read(ref _closed) != 0;

    /// <inheritdoc />
    public ReaderSessionInfo GetSessionInfo()
    {
        var state = navigator.CurrentState;
        return new ReaderSessionInfo(
            ComicId: source.ComicId,
            Title: source.Title,
            Format: source.Format,
            PageCount: state.PageCount,
            CurrentPageIndex: state.CurrentPageIndex,
            ReadingDirection: state.ReadingDirection,
            ReadingMode: state.ReadingMode,
            HasStarted: navigator.HasStarted,
            IsCompleted: state.IsCompleted,
            IsClosed: IsClosed,
            CoverCandidate: source.CoverCandidate);
    }

    /// <inheritdoc />
    public ReaderPageInfo? GetCurrentPage()
    {
        EnsureOpen();
        var state = navigator.CurrentState;
        if (!state.HasPages)
        {
            return null;
        }

        return GetPageMetadata(state.CurrentPageIndex);
    }

    /// <inheritdoc />
    public ReaderPageInfo GetPageMetadata(int pageIndex)
    {
        EnsureOpen();
        if (pageIndex < 0 || pageIndex >= _pages.Length)
        {
            throw new ArgumentOutOfRangeException(
                nameof(pageIndex),
                pageIndex,
                $"Page index {pageIndex} is out of range for comic '{source.ComicId.Value}' with {_pages.Length} pages.");
        }

        lock (_pageMetadataGate)
        {
            return _pages[pageIndex];
        }
    }

    /// <inheritdoc />
    public async Task<ReaderPageContent> LoadPageAsync(int pageIndex, CancellationToken cancellationToken)
    {
        EnsureOpen();
        cancellationToken.ThrowIfCancellationRequested();

        if (pageIndex < 0 || pageIndex >= _pages.Length)
        {
            throw new ArgumentOutOfRangeException(
                nameof(pageIndex),
                pageIndex,
                $"Page index {pageIndex} is out of range for comic '{source.ComicId.Value}' with {_pages.Length} pages.");
        }

        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _sessionCts.Token);
        var effectiveToken = linkedCts.Token;

        var pageDescriptor = GetPageMetadata(pageIndex);
        var stream = await source.OpenPageStreamAsync(pageIndex, effectiveToken).ConfigureAwait(false);

        try
        {
            var metadata = await imageInspector.InspectAsync(stream, pageDescriptor.SizeBytes, effectiveToken)
                .ConfigureAwait(false);

            var enrichedPage = pageDescriptor with
            {
                Format = metadata.Format,
                Width = metadata.Width,
                Height = metadata.Height,
                SizeBytes = metadata.SizeBytes ?? pageDescriptor.SizeBytes,
            };

            lock (_pageMetadataGate)
            {
                _pages[pageIndex] = enrichedPage;
            }

            ScheduleBoundedPrefetch(pageIndex);
            return new ReaderPageContent(enrichedPage, metadata, stream);
        }
        catch
        {
            await stream.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <inheritdoc />
    public Task<ReaderPageContent> LoadCurrentPageAsync(CancellationToken cancellationToken)
    {
        EnsureOpen();
        var state = navigator.CurrentState;
        if (!state.HasPages)
        {
            throw new ReaderException($"Comic '{source.ComicId.Value}' contains no readable pages.");
        }

        return LoadPageAsync(state.CurrentPageIndex, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<ReaderNavigationState> MoveFirstAsync(CancellationToken cancellationToken)
    {
        EnsureOpen();
        cancellationToken.ThrowIfCancellationRequested();

        var changed = navigator.MoveFirst();
        var state = navigator.CurrentState;
        await HandleProgressAfterNavigationAsync(changed, state, directionChanged: false, cancellationToken)
            .ConfigureAwait(false);
        return state;
    }

    /// <inheritdoc />
    public async Task<ReaderNavigationState> MoveLastAsync(CancellationToken cancellationToken)
    {
        EnsureOpen();
        cancellationToken.ThrowIfCancellationRequested();

        var changed = navigator.MoveLast();
        var state = navigator.CurrentState;
        await HandleProgressAfterNavigationAsync(changed, state, directionChanged: false, cancellationToken)
            .ConfigureAwait(false);
        return state;
    }

    /// <inheritdoc />
    public async Task<ReaderNavigationState> MoveNextAsync(CancellationToken cancellationToken)
    {
        EnsureOpen();
        cancellationToken.ThrowIfCancellationRequested();

        var changed = navigator.MoveNext();
        var state = navigator.CurrentState;
        await HandleProgressAfterNavigationAsync(changed, state, directionChanged: false, cancellationToken)
            .ConfigureAwait(false);
        return state;
    }

    /// <inheritdoc />
    public async Task<ReaderNavigationState> MovePreviousAsync(CancellationToken cancellationToken)
    {
        EnsureOpen();
        cancellationToken.ThrowIfCancellationRequested();

        var changed = navigator.MovePrevious();
        var state = navigator.CurrentState;
        await HandleProgressAfterNavigationAsync(changed, state, directionChanged: false, cancellationToken)
            .ConfigureAwait(false);
        return state;
    }

    /// <inheritdoc />
    public async Task<ReaderNavigationState> MoveToPageAsync(int pageIndex, CancellationToken cancellationToken)
    {
        EnsureOpen();
        cancellationToken.ThrowIfCancellationRequested();

        var changed = navigator.MoveToPage(pageIndex);
        var state = navigator.CurrentState;
        await HandleProgressAfterNavigationAsync(changed, state, directionChanged: false, cancellationToken)
            .ConfigureAwait(false);
        return state;
    }

    /// <inheritdoc />
    public async Task<ReaderNavigationState> SetReadingDirectionAsync(
        ReadingDirection readingDirection,
        CancellationToken cancellationToken)
    {
        EnsureOpen();
        cancellationToken.ThrowIfCancellationRequested();

        var changed = navigator.SetReadingDirection(readingDirection);
        var state = navigator.CurrentState;
        await HandleProgressAfterNavigationAsync(changed, state, directionChanged: changed, cancellationToken)
            .ConfigureAwait(false);
        return state;
    }

    /// <inheritdoc />
    public ReaderNavigationState SetReadingMode(ReadingMode readingMode)
    {
        EnsureOpen();
        navigator.SetReadingMode(readingMode);
        return navigator.CurrentState;
    }

    /// <inheritdoc />
    public async Task SaveProgressAsync(CancellationToken cancellationToken)
    {
        EnsureOpen();
        cancellationToken.ThrowIfCancellationRequested();

        await FlushProgressCoreAsync(force: true, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task CloseAsync(CancellationToken cancellationToken = default)
    {
        if (Interlocked.Exchange(ref _closed, 1) != 0)
        {
            return;
        }

        await CancelAndAwaitPrefetchAsync().ConfigureAwait(false);
        await _sessionCts.CancelAsync().ConfigureAwait(false);

        try
        {
            await FlushProgressCoreAsync(force: false, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            await source.DisposeAsync().ConfigureAwait(false);
            _sessionCts.Dispose();
            _progressGate.Dispose();
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await CloseAsync(CancellationToken.None).ConfigureAwait(false);
    }

    /// <summary>
    /// Ensures the session is still open, throwing <see cref="ReaderSessionClosedException"/> otherwise.
    /// </summary>
    private void EnsureOpen()
    {
        if (IsClosed)
        {
            throw new ReaderSessionClosedException(source.ComicId);
        }
    }

    /// <summary>
    /// Evaluates whether navigation or reading-direction changes should be persisted immediately or deferred.
    /// </summary>
    /// <param name="changed">Whether state changed.</param>
    /// <param name="state">The current navigation state.</param>
    /// <param name="directionChanged">Whether the reading direction changed.</param>
    /// <param name="cancellationToken">The token used to cancel persistence.</param>
    private async Task HandleProgressAfterNavigationAsync(
        bool changed,
        ReaderNavigationState state,
        bool directionChanged,
        CancellationToken cancellationToken)
    {
        if (!persistProgress || !state.HasPages)
        {
            return;
        }

        if (!changed && !navigator.HasStarted)
        {
            return;
        }

        var shouldPersistNow = false;

        await _progressGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var isDifferentFromLastPersisted =
                _lastPersistedPageIndex != state.CurrentPageIndex ||
                _lastPersistedDirection != state.ReadingDirection;

            if (!isDifferentFromLastPersisted)
            {
                return;
            }

            _isProgressDirty = true;

            var now = dateTimeProvider.UtcNow;
            var minInterval = options.ProgressPersistenceMinInterval < TimeSpan.Zero
                ? TimeSpan.Zero
                : options.ProgressPersistenceMinInterval;

            shouldPersistNow =
                state.IsCompleted ||
                directionChanged ||
                _lastPersistedAtUtc is null ||
                (now - _lastPersistedAtUtc.Value) >= minInterval;

            if (shouldPersistNow)
            {
                await PersistStateLockedAsync(state, cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            _progressGate.Release();
        }
    }

    /// <summary>
    /// Flushes reading progress if dirty (or unconditionally when <paramref name="force"/> is <see langword="true"/>).
    /// </summary>
    /// <param name="force">Whether to persist even when no dirty flag is currently set.</param>
    /// <param name="cancellationToken">The token used to cancel persistence.</param>
    private async Task FlushProgressCoreAsync(bool force, CancellationToken cancellationToken)
    {
        var state = navigator.CurrentState;
        if (!persistProgress || !state.HasPages)
        {
            return;
        }

        await _progressGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!force && !_isProgressDirty)
            {
                return;
            }

            await PersistStateLockedAsync(state, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _progressGate.Release();
        }
    }

    /// <summary>
    /// Persists the specified navigation state through <see cref="IReadingProgressService"/> while holding <see cref="_progressGate"/>.
    /// </summary>
    /// <param name="state">The navigation state to persist.</param>
    /// <param name="cancellationToken">The token used to cancel persistence.</param>
    private async Task PersistStateLockedAsync(ReaderNavigationState state, CancellationToken cancellationToken)
    {
        var request = new UpdateReadingProgressRequest(
            ComicId: source.ComicId.Value,
            PageIndex: state.CurrentPageIndex,
            LastPosition: state.IsCompleted ? 1.0 : 0.0,
            ReadingDirection: state.ReadingDirection);

        await readingProgressService.UpdateProgressAsync(request, cancellationToken).ConfigureAwait(false);

        _isProgressDirty = false;
        _lastPersistedAtUtc = dateTimeProvider.UtcNow;
        _lastPersistedPageIndex = state.CurrentPageIndex;
        _lastPersistedDirection = state.ReadingDirection;
    }

    /// <summary>
    /// Starts a bounded, cancellable background prefetch of upcoming pages into the disposable page cache.
    /// </summary>
    /// <param name="currentPageIndex">The zero-based page index just loaded.</param>
    private void ScheduleBoundedPrefetch(int currentPageIndex)
    {
        var prefetchAhead = Math.Clamp(options.PrefetchAheadCount, 0, 3);
        if (prefetchAhead == 0 || !options.UseDiskPageCache || IsClosed)
        {
            return;
        }

        var nextStart = currentPageIndex + 1;
        if (nextStart >= _pages.Length)
        {
            return;
        }

        var nextEnd = Math.Min(_pages.Length - 1, currentPageIndex + prefetchAhead);

        CancellationTokenSource? previousCts;
        CancellationTokenSource nextCts;

        lock (_prefetchGate)
        {
            if (IsClosed)
            {
                return;
            }

            previousCts = _activePrefetchCts;
            nextCts = CancellationTokenSource.CreateLinkedTokenSource(_sessionCts.Token);
            _activePrefetchCts = nextCts;
            _activePrefetchTask = PrefetchRangeAsync(nextStart, nextEnd, nextCts.Token);
        }

        if (previousCts is not null)
        {
            try
            {
                previousCts.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // Already disposed during concurrent close.
            }
            finally
            {
                previousCts.Dispose();
            }
        }
    }

    /// <summary>
    /// Prefetches a bounded range of upcoming pages into the disposable cache and immediately disposes the temporary stream handles.
    /// </summary>
    /// <param name="startIndex">The first zero-based page index to prefetch.</param>
    /// <param name="endIndex">The last zero-based page index to prefetch (inclusive).</param>
    /// <param name="cancellationToken">The token cancelling this prefetch window.</param>
    private async Task PrefetchRangeAsync(int startIndex, int endIndex, CancellationToken cancellationToken)
    {
        for (var index = startIndex; index <= endIndex; index++)
        {
            if (cancellationToken.IsCancellationRequested || IsClosed)
            {
                return;
            }

            try
            {
                await using var stream = await source.OpenPageStreamAsync(index, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (ObjectDisposedException)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogDebug(
                    ex,
                    "Bounded prefetch skipped page {PageIndex} for comic '{ComicId}'.",
                    index,
                    source.ComicId.Value);
            }
        }
    }

    /// <summary>
    /// Cancels and awaits any active background prefetch task before releasing the content source.
    /// </summary>
    private async Task CancelAndAwaitPrefetchAsync()
    {
        CancellationTokenSource? cts;
        Task prefetchTask;

        lock (_prefetchGate)
        {
            cts = _activePrefetchCts;
            _activePrefetchCts = null;
            prefetchTask = _activePrefetchTask;
            _activePrefetchTask = Task.CompletedTask;
        }

        if (cts is not null)
        {
            try
            {
                await cts.CancelAsync().ConfigureAwait(false);
            }
            catch (ObjectDisposedException)
            {
                // Already disposed.
            }
        }

        try
        {
            await prefetchTask.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Expected on session close.
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Ignored prefetch fault during session shutdown for '{ComicId}'.", source.ComicId.Value);
        }
        finally
        {
            cts?.Dispose();
        }
    }
}
