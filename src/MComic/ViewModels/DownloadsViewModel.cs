using System.Collections.ObjectModel;
using MComic.Application.Services;
using MComic.Models;
using MComic.Mvvm;
using MComic.Services.Downloads;
using MComic.Services.Interaction;
using MComic.Services.Localization;
using MComic.Services.Navigation;

namespace MComic.ViewModels;

/// <summary>
/// Presentation ViewModel for the Downloads screen displaying active downloads,
/// failed operations, and locally stored offline comics.
/// </summary>
/// <param name="localLibraryService">The application service for offline comic content.</param>
/// <param name="catalogService">The application catalog service used to resolve comic titles.</param>
/// <param name="downloadTracker">The active and failed download tracker.</param>
/// <param name="navigationService">The Shell navigation service.</param>
/// <param name="dialogService">The confirmation dialog service.</param>
/// <param name="localization">The localization service.</param>
/// <param name="uiDispatcher">The UI thread dispatcher.</param>
public sealed class DownloadsViewModel(
    ILocalLibraryService localLibraryService,
    IComicCatalogService catalogService,
    IDownloadTrackerService downloadTracker,
    INavigationService navigationService,
    IDialogService dialogService,
    ILocalizationService localization,
    IUiDispatcher uiDispatcher) : ViewModelBase(localization), IDisposable
{
    /// <summary>
    /// Tracks whether this ViewModel is subscribed to download tracker events.
    /// </summary>
    private bool _subscribed;

    /// <summary>
    /// Tracks whether this instance has been disposed.
    /// </summary>
    private bool _disposed;

    /// <summary>
    /// Gets the currently running downloads.
    /// </summary>
    public ObservableCollection<DownloadEntryItem> ActiveDownloads { get; } = [];

    /// <summary>
    /// Gets the recently failed downloads that can be retried or dismissed.
    /// </summary>
    public ObservableCollection<DownloadEntryItem> FailedDownloads { get; } = [];

    /// <summary>
    /// Gets the comics currently stored locally for offline reading.
    /// </summary>
    public ObservableCollection<DownloadEntryItem> DownloadedComics { get; } = [];

    /// <summary>
    /// Gets a value indicating whether there are active downloads.
    /// </summary>
    public bool HasActiveDownloads => ActiveDownloads.Count > 0;

    /// <summary>
    /// Gets a value indicating whether there are failed downloads.
    /// </summary>
    public bool HasFailedDownloads => FailedDownloads.Count > 0;

    /// <summary>
    /// Gets a value indicating whether there are downloaded offline comics.
    /// </summary>
    public bool HasDownloadedComics => DownloadedComics.Count > 0;

    /// <summary>
    /// Gets a value indicating whether there are no active, failed, or completed downloads.
    /// </summary>
    public bool IsEmpty => !HasActiveDownloads && !HasFailedDownloads && !HasDownloadedComics && !IsBusy;

    /// <summary>
    /// Gets the command that refreshes active, failed, and downloaded items.
    /// </summary>
    public AsyncRelayCommand LoadCommand => field ??= new AsyncRelayCommand(LoadAsync);

    /// <summary>
    /// Gets the command that opens a downloaded comic in the Reader.
    /// </summary>
    public AsyncRelayCommand<DownloadEntryItem> OpenDownloadedComicCommand =>
        field ??= new AsyncRelayCommand<DownloadEntryItem>(OpenDownloadedComicAsync);

    /// <summary>
    /// Gets the command that cancels an active download.
    /// </summary>
    public RelayCommand<DownloadEntryItem> CancelDownloadCommand =>
        field ??= new RelayCommand<DownloadEntryItem>(CancelDownload);

    /// <summary>
    /// Gets the command that retries a failed download.
    /// </summary>
    public AsyncRelayCommand<DownloadEntryItem> RetryDownloadCommand =>
        field ??= new AsyncRelayCommand<DownloadEntryItem>(RetryDownloadAsync);

    /// <summary>
    /// Gets the command that dismisses a failed download entry.
    /// </summary>
    public RelayCommand<DownloadEntryItem> DismissFailedCommand =>
        field ??= new RelayCommand<DownloadEntryItem>(DismissFailed);

    /// <summary>
    /// Gets the command that confirms and removes a locally downloaded comic.
    /// </summary>
    public AsyncRelayCommand<DownloadEntryItem> RemoveDownloadCommand =>
        field ??= new AsyncRelayCommand<DownloadEntryItem>(RemoveDownloadAsync);

    /// <summary>
    /// Loads active downloads, recent failures, and offline downloaded comics.
    /// </summary>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A task representing the asynchronous load operation.</returns>
    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        EnsureSubscribed();

        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        ClearError();

        try
        {
            var localContents = await localLibraryService.GetLocallyAvailableComicsAsync(cancellationToken)
                .ConfigureAwait(false);
            var libraryComics = await catalogService.GetLibraryComicsAsync(cancellationToken)
                .ConfigureAwait(false);

            var titleMap = libraryComics.ToDictionary(
                comic => comic.Id,
                comic => comic.Title,
                StringComparer.Ordinal);

            var completedItems = localContents
                .OrderByDescending(content => content.StoredAt)
                .Select(content =>
                {
                    var comicId = content.ComicId.Value;
                    var title = titleMap.TryGetValue(comicId, out var resolvedTitle)
                        ? resolvedTitle
                        : content.FileInfo.FileName;

                    return new DownloadEntryItem(
                        comicId,
                        title,
                        DownloadItemStatus.Completed,
                        content.FileInfo.FileSizeBytes);
                })
                .ToList();

            uiDispatcher.Dispatch(() =>
            {
                SyncTrackerLists();
                DownloadedComics.Clear();
                foreach (var item in completedItems)
                {
                    DownloadedComics.Add(item);
                }

                NotifySectionFlags();
            });
        }
        catch (OperationCanceledException)
        {
            // Ignore cancellation.
        }
        catch (Exception ex)
        {
            uiDispatcher.Dispatch(() => ErrorMessage = MapExceptionToMessage(ex));
        }
        finally
        {
            uiDispatcher.Dispatch(() =>
            {
                IsBusy = false;
                OnPropertyChanged(nameof(IsEmpty));
            });
        }
    }

    /// <summary>
    /// Confirms and removes the locally stored offline content for the specified download entry.
    /// </summary>
    /// <param name="entry">The downloaded comic entry.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A task representing the removal operation.</returns>
    public async Task RemoveDownloadAsync(DownloadEntryItem? entry, CancellationToken cancellationToken = default)
    {
        if (entry is null)
        {
            return;
        }

        var confirmed = await dialogService.ConfirmAsync(
            Strings.GetString("Downloads_RemoveConfirmTitle"),
            Strings.Format("Downloads_RemoveConfirmMessage", entry.Title),
            Strings.GetString("Common_Remove"),
            Strings.GetString("Common_Cancel")).ConfigureAwait(false);

        if (!confirmed)
        {
            return;
        }

        ClearError();
        try
        {
            await localLibraryService.RemoveLocalComicContentAsync(entry.ComicId, cancellationToken)
                .ConfigureAwait(false);

            uiDispatcher.Dispatch(() =>
            {
                DownloadedComics.Remove(entry);
                NotifySectionFlags();
            });
        }
        catch (OperationCanceledException)
        {
            // Ignore cancellation.
        }
        catch (Exception ex)
        {
            uiDispatcher.Dispatch(() => ErrorMessage = MapExceptionToMessage(ex));
        }
    }

    /// <summary>
    /// Detaches download tracker event subscriptions when the Downloads tab disappears without permanently
    /// disposing the ViewModel, allowing safe re-subscription when the user returns.
    /// </summary>
    public void Unsubscribe()
    {
        if (_subscribed)
        {
            downloadTracker.StateChanged -= OnDownloadTrackerStateChanged;
            _subscribed = false;
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Unsubscribe();
    }

    /// <summary>
    /// Opens a downloaded comic directly in the Reader.
    /// </summary>
    /// <param name="entry">The downloaded comic entry.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task representing navigation.</returns>
    private Task OpenDownloadedComicAsync(DownloadEntryItem? entry, CancellationToken cancellationToken)
    {
        return entry is null
            ? Task.CompletedTask
            : navigationService.OpenReaderAsync(entry.ComicId, cancellationToken);
    }

    /// <summary>
    /// Cancels an active download.
    /// </summary>
    /// <param name="entry">The active download entry.</param>
    private void CancelDownload(DownloadEntryItem? entry)
    {
        if (entry is not null)
        {
            downloadTracker.CancelDownload(entry.ComicId);
        }
    }

    /// <summary>
    /// Retries a failed download and reloads completed entries upon completion.
    /// </summary>
    /// <param name="entry">The failed download entry.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task representing the retry operation.</returns>
    private async Task RetryDownloadAsync(DownloadEntryItem? entry, CancellationToken cancellationToken)
    {
        if (entry is null)
        {
            return;
        }

        await downloadTracker.RetryDownloadAsync(entry.ComicId, cancellationToken).ConfigureAwait(false);
        await LoadAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Dismisses a failed download entry from the failure list.
    /// </summary>
    /// <param name="entry">The failed download entry.</param>
    private void DismissFailed(DownloadEntryItem? entry)
    {
        if (entry is not null)
        {
            downloadTracker.DismissFailedDownload(entry.ComicId);
        }
    }

    /// <summary>
    /// Subscribes once to <see cref="IDownloadTrackerService.StateChanged"/> when not permanently disposed.
    /// </summary>
    private void EnsureSubscribed()
    {
        if (!_disposed && !_subscribed)
        {
            downloadTracker.StateChanged += OnDownloadTrackerStateChanged;
            _subscribed = true;
        }
    }

    /// <summary>
    /// Refreshes active and failed download collections when tracker state changes.
    /// </summary>
    /// <param name="sender">The event sender.</param>
    /// <param name="e">The event arguments.</param>
    private void OnDownloadTrackerStateChanged(object? sender, EventArgs e)
    {
        uiDispatcher.Dispatch(() =>
        {
            SyncTrackerLists();
            NotifySectionFlags();
        });
    }

    /// <summary>
    /// Synchronizes <see cref="ActiveDownloads"/> and <see cref="FailedDownloads"/> from <see cref="IDownloadTrackerService"/>.
    /// </summary>
    private void SyncTrackerLists()
    {
        ActiveDownloads.Clear();
        foreach (var active in downloadTracker.ActiveDownloads)
        {
            ActiveDownloads.Add(active);
        }

        FailedDownloads.Clear();
        foreach (var failed in downloadTracker.FailedDownloads)
        {
            FailedDownloads.Add(failed);
        }
    }

    /// <summary>
    /// Raises property-change notifications for section visibility flags.
    /// </summary>
    private void NotifySectionFlags()
    {
        OnPropertyChanged(nameof(HasActiveDownloads));
        OnPropertyChanged(nameof(HasFailedDownloads));
        OnPropertyChanged(nameof(HasDownloadedComics));
        OnPropertyChanged(nameof(IsEmpty));
    }
}
