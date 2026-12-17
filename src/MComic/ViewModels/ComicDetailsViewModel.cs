using MComic.Application.Contracts;
using MComic.Application.Services;
using MComic.Models;
using MComic.Mvvm;
using MComic.Services.Covers;
using MComic.Services.Downloads;
using MComic.Services.Interaction;
using MComic.Services.Localization;
using MComic.Services.Navigation;

namespace MComic.ViewModels;

/// <summary>
/// Presentation ViewModel for the Comic Details screen displaying full comic metadata,
/// reading progress, favorite status, and download management actions.
/// </summary>
/// <param name="catalogService">The application catalog service.</param>
/// <param name="favoriteService">The application favorite service.</param>
/// <param name="localLibraryService">The application local library service.</param>
/// <param name="downloadTracker">The download tracker service.</param>
/// <param name="coverService">The lazy cover loading service.</param>
/// <param name="navigationService">The Shell navigation service.</param>
/// <param name="dialogService">The confirmation dialog service.</param>
/// <param name="localization">The localization service.</param>
/// <param name="uiDispatcher">The UI thread dispatcher.</param>
public sealed class ComicDetailsViewModel(
    IComicCatalogService catalogService,
    IFavoriteService favoriteService,
    ILocalLibraryService localLibraryService,
    IDownloadTrackerService downloadTracker,
    IComicCoverService coverService,
    INavigationService navigationService,
    IDialogService dialogService,
    ILocalizationService localization,
    IUiDispatcher uiDispatcher) : ViewModelBase(localization), IDisposable
{
    /// <summary>
    /// Backing field for <see cref="Comic"/>.
    /// </summary>
    private ComicDetailsDto? _comic;

    /// <summary>
    /// Backing field for <see cref="CoverBytes"/>.
    /// </summary>
    private byte[]? _coverBytes;

    /// <summary>
    /// Backing field for <see cref="IsDownloading"/>.
    /// </summary>
    private bool _isDownloading;

    /// <summary>
    /// Backing field for <see cref="DownloadProgressPercentage"/>.
    /// </summary>
    private double? _downloadProgressPercentage;

    /// <summary>
    /// Tracks whether the ViewModel has subscribed to download tracker events.
    /// </summary>
    private bool _subscribed;

    /// <summary>
    /// Holds the currently observed download entry so its <c>PropertyChanged</c> handler is always detached cleanly.
    /// </summary>
    private DownloadEntryItem? _trackedEntry;

    /// <summary>
    /// Tracks whether this instance has been disposed.
    /// </summary>
    private bool _disposed;

    /// <summary>
    /// Gets the currently loaded comic details DTO.
    /// </summary>
    public ComicDetailsDto? Comic
    {
        get => _comic;
        private set
        {
            if (SetProperty(ref _comic, value))
            {
                NotifyDetailProperties();
            }
        }
    }

    /// <summary>
    /// Gets a value indicating whether comic details have been loaded.
    /// </summary>
    public bool HasComic => _comic is not null;

    /// <summary>
    /// Gets the loaded cover image bytes, or <see langword="null"/> when unavailable.
    /// </summary>
    public byte[]? CoverBytes
    {
        get => _coverBytes;
        private set
        {
            if (SetProperty(ref _coverBytes, value))
            {
                OnPropertyChanged(nameof(HasCover));
            }
        }
    }

    /// <summary>
    /// Gets a value indicating whether a cover image is loaded.
    /// </summary>
    public bool HasCover => _coverBytes is { Length: > 0 };

    /// <summary>
    /// Gets the comic title or an empty string when not loaded.
    /// </summary>
    public string Title => _comic?.Title ?? string.Empty;

    /// <summary>
    /// Gets the comic description or a localized fallback message.
    /// </summary>
    public string Description =>
        !string.IsNullOrWhiteSpace(_comic?.Description)
            ? _comic.Description
            : !string.IsNullOrWhiteSpace(_comic?.Metadata.Summary)
                ? _comic.Metadata.Summary
                : Strings.GetString("Details_NoDescription");

    /// <summary>
    /// Gets the formatted comic format label.
    /// </summary>
    public string FormatLabel => _comic?.Format.ToString().ToUpperInvariant() ?? Strings.GetString("Common_Unknown");

    /// <summary>
    /// Gets the series identifier or a localized unavailable label.
    /// </summary>
    public string SeriesLabel => !string.IsNullOrWhiteSpace(_comic?.SeriesId)
        ? _comic.SeriesId
        : Strings.GetString("Common_Unknown");

    /// <summary>
    /// Gets the issue number label or a localized unavailable label.
    /// </summary>
    public string IssueLabel => !string.IsNullOrWhiteSpace(_comic?.IssueNumber)
        ? _comic.IssueNumber
        : Strings.GetString("Common_Unknown");

    /// <summary>
    /// Gets the formatted writers list or a localized unavailable label.
    /// </summary>
    public string WritersLabel => FormatList(_comic?.Metadata.Writers);

    /// <summary>
    /// Gets the formatted artists list or a localized unavailable label.
    /// </summary>
    public string ArtistsLabel => FormatList(_comic?.Metadata.Artists);

    /// <summary>
    /// Gets the publisher name or a localized unavailable label.
    /// </summary>
    public string PublisherLabel => !string.IsNullOrWhiteSpace(_comic?.Metadata.Publisher)
        ? _comic.Metadata.Publisher
        : Strings.GetString("Common_Unknown");

    /// <summary>
    /// Gets the formatted genres list or a localized unavailable label.
    /// </summary>
    public string GenresLabel => FormatList(_comic?.Metadata.Genres);

    /// <summary>
    /// Gets the formatted tags list or a localized unavailable label.
    /// </summary>
    public string TagsLabel => FormatList(_comic?.Metadata.Tags);

    /// <summary>
    /// Gets a value indicating whether the comic is marked as a favorite.
    /// </summary>
    public bool IsFavorite => _comic?.IsFavorite ?? false;

    /// <summary>
    /// Gets a value indicating whether the comic is available offline.
    /// </summary>
    public bool IsAvailableOffline => _comic?.IsAvailableOffline ?? false;

    /// <summary>
    /// Gets the localized primary read button label (<c>Read</c> or <c>Continue Reading</c>).
    /// </summary>
    public string ReadButtonLabel => _comic?.ReadingProgress.HasStarted == true && !_comic.ReadingProgress.IsCompleted
        ? Strings.GetString("Common_ContinueReading")
        : Strings.GetString("Common_Read");

    /// <summary>
    /// Gets the localized favorite toggle button label.
    /// </summary>
    public string FavoriteButtonLabel => IsFavorite
        ? Strings.GetString("Common_RemoveFavorite")
        : Strings.GetString("Common_AddFavorite");

    /// <summary>
    /// Gets the localized offline availability status label.
    /// </summary>
    public string OfflineStatusLabel => IsAvailableOffline
        ? Strings.GetString("Common_OfflineAvailable")
        : Strings.GetString("Common_OnlineOnly");

    /// <summary>
    /// Gets the localized reading progress summary text.
    /// </summary>
    public string ProgressSummaryLabel
    {
        get
        {
            if (_comic is null || !_comic.ReadingProgress.HasStarted)
            {
                return Strings.GetString("Details_NotStarted");
            }

            if (_comic.ReadingProgress.TotalPages > 0)
            {
                return Strings.Format(
                    "Details_PageProgressFormat",
                    _comic.ReadingProgress.CurrentPageIndex + 1,
                    _comic.ReadingProgress.TotalPages,
                    _comic.ReadingProgress.CompletionPercentage);
            }

            return Strings.Format("Common_ProgressPercent", _comic.ReadingProgress.CompletionPercentage);
        }
    }

    /// <summary>
    /// Gets the normalized reading progress (<c>0.0</c> to <c>1.0</c>).
    /// </summary>
    public double NormalizedReadingProgress =>
        Math.Clamp((_comic?.ReadingProgress.CompletionPercentage ?? 0.0) / 100.0, 0.0, 1.0);

    /// <summary>
    /// Gets a value indicating whether a download is currently running for this comic.
    /// </summary>
    public bool IsDownloading
    {
        get => _isDownloading;
        private set
        {
            if (SetProperty(ref _isDownloading, value))
            {
                OnPropertyChanged(nameof(CanDownload));
                OnPropertyChanged(nameof(CanRemoveDownload));
                OnPropertyChanged(nameof(DownloadProgressLabel));
            }
        }
    }

    /// <summary>
    /// Gets the current download progress percentage (<c>0.0</c> to <c>100.0</c>), or <see langword="null"/>.
    /// </summary>
    public double? DownloadProgressPercentage
    {
        get => _downloadProgressPercentage;
        private set
        {
            if (SetProperty(ref _downloadProgressPercentage, value))
            {
                OnPropertyChanged(nameof(NormalizedDownloadProgress));
                OnPropertyChanged(nameof(DownloadProgressLabel));
            }
        }
    }

    /// <summary>
    /// Gets the normalized download progress (<c>0.0</c> to <c>1.0</c>).
    /// </summary>
    public double NormalizedDownloadProgress =>
        Math.Clamp((_downloadProgressPercentage ?? 0.0) / 100.0, 0.0, 1.0);

    /// <summary>
    /// Gets the localized download progress text.
    /// </summary>
    public string DownloadProgressLabel => _downloadProgressPercentage.HasValue
        ? Strings.Format("Details_DownloadingProgress", _downloadProgressPercentage.Value)
        : Strings.GetString("Details_DownloadingUnknown");

    /// <summary>
    /// Gets a value indicating whether the Download action can be invoked.
    /// </summary>
    public bool CanDownload => HasComic && !IsAvailableOffline && !IsDownloading;

    /// <summary>
    /// Gets a value indicating whether the Remove Download action can be invoked.
    /// </summary>
    public bool CanRemoveDownload => HasComic && IsAvailableOffline && !IsDownloading;

    /// <summary>
    /// Gets the command that opens the Comic Reader for this comic.
    /// </summary>
    public AsyncRelayCommand ReadCommand => field ??= new AsyncRelayCommand(ReadAsync);

    /// <summary>
    /// Gets the command that toggles the comic's favorite status.
    /// </summary>
    public AsyncRelayCommand ToggleFavoriteCommand => field ??= new AsyncRelayCommand(ToggleFavoriteAsync);

    /// <summary>
    /// Gets the command that downloads the comic for offline reading.
    /// </summary>
    public AsyncRelayCommand DownloadCommand => field ??= new AsyncRelayCommand(DownloadAsync);

    /// <summary>
    /// Gets the command that cancels an in-flight download for this comic.
    /// </summary>
    public RelayCommand CancelDownloadCommand => field ??= new RelayCommand(CancelDownload);

    /// <summary>
    /// Gets the command that confirms and removes local downloaded content for this comic.
    /// </summary>
    public AsyncRelayCommand RemoveDownloadCommand => field ??= new AsyncRelayCommand(RemoveDownloadAsync);

    /// <summary>
    /// Loads full comic details, synchronizes download state, and fetches the cover image.
    /// </summary>
    /// <param name="comicId">The unique comic identifier.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A task representing the asynchronous load operation.</returns>
    public async Task LoadAsync(string comicId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(comicId))
        {
            ErrorMessage = Strings.GetString("Common_ErrorNotFound");
            return;
        }

        EnsureSubscribed();
        IsBusy = true;
        ClearError();

        try
        {
            var details = await catalogService.GetComicDetailsAsync(comicId, cancellationToken)
                .ConfigureAwait(false);

            uiDispatcher.Dispatch(() =>
            {
                Comic = details;
                SyncDownloadState(details.Id);
            });

            if (!string.IsNullOrWhiteSpace(details.CoverResourceId))
            {
                var coverBytes = await coverService.GetCoverBytesAsync(
                    details.ProviderId,
                    details.CoverResourceId,
                    cancellationToken).ConfigureAwait(false);

                if (coverBytes is { Length: > 0 })
                {
                    uiDispatcher.Dispatch(() => CoverBytes = coverBytes);
                }
            }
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
            uiDispatcher.Dispatch(() => IsBusy = false);
        }
    }

    /// <summary>
    /// Toggles the favorite status of the loaded comic.
    /// </summary>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A task representing the update operation.</returns>
    public async Task ToggleFavoriteAsync(CancellationToken cancellationToken = default)
    {
        if (_comic is null)
        {
            return;
        }

        ClearError();
        try
        {
            var updated = await favoriteService.SetFavoriteAsync(
                new SetFavoriteRequest(_comic.Id, !_comic.IsFavorite),
                cancellationToken).ConfigureAwait(false);

            uiDispatcher.Dispatch(() =>
            {
                Comic = _comic with { IsFavorite = updated.IsFavorite };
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
    /// Starts downloading the loaded comic and refreshes offline status upon completion.
    /// </summary>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A task representing the download operation.</returns>
    public async Task DownloadAsync(CancellationToken cancellationToken = default)
    {
        if (_comic is null)
        {
            return;
        }

        ClearError();
        var targetId = _comic.Id;
        var targetTitle = _comic.Title;

        try
        {
            await downloadTracker.StartDownloadAsync(targetId, targetTitle, overwriteExisting: false, cancellationToken)
                .ConfigureAwait(false);

            var isOffline = await localLibraryService.IsAvailableOfflineAsync(targetId, cancellationToken)
                .ConfigureAwait(false);

            uiDispatcher.Dispatch(() =>
            {
                if (_comic is not null && string.Equals(_comic.Id, targetId, StringComparison.Ordinal))
                {
                    Comic = _comic with { IsAvailableOffline = isOffline };
                    SyncDownloadState(targetId);
                }
            });
        }
        catch (OperationCanceledException)
        {
            // Ignore cancellation when leaving the screen or canceling the download.
        }
        catch (Exception ex)
        {
            uiDispatcher.Dispatch(() => ErrorMessage = MapExceptionToMessage(ex));
        }
    }

    /// <summary>
    /// Cancels an active download for the loaded comic.
    /// </summary>
    public void CancelDownload()
    {
        if (_comic is not null)
        {
            downloadTracker.CancelDownload(_comic.Id);
        }
    }

    /// <summary>
    /// Prompts the user for confirmation and removes locally downloaded content for the loaded comic.
    /// </summary>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A task representing the removal operation.</returns>
    public async Task RemoveDownloadAsync(CancellationToken cancellationToken = default)
    {
        if (_comic is null || !_comic.IsAvailableOffline)
        {
            return;
        }

        var confirmed = await dialogService.ConfirmAsync(
            Strings.GetString("Details_RemoveDownloadTitle"),
            Strings.Format("Details_RemoveDownloadMessage", _comic.Title),
            Strings.GetString("Common_Remove"),
            Strings.GetString("Common_Cancel")).ConfigureAwait(false);

        if (!confirmed)
        {
            return;
        }

        ClearError();
        try
        {
            await localLibraryService.RemoveLocalComicContentAsync(_comic.Id, cancellationToken)
                .ConfigureAwait(false);

            uiDispatcher.Dispatch(() =>
            {
                if (_comic is not null)
                {
                    Comic = _comic with { IsAvailableOffline = false };
                }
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
    /// Detaches download tracker and entry event subscriptions when the page disappears so repeated
    /// navigation cycles never leak event handlers.
    /// </summary>
    public void Unsubscribe()
    {
        if (_subscribed)
        {
            downloadTracker.StateChanged -= OnDownloadTrackerStateChanged;
            _subscribed = false;
        }

        DetachTrackedEntry();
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
    /// Navigates to the Comic Reader for the loaded comic.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task representing navigation.</returns>
    private Task ReadAsync(CancellationToken cancellationToken)
    {
        return _comic is null
            ? Task.CompletedTask
            : navigationService.OpenReaderAsync(_comic.Id, cancellationToken);
    }

    /// <summary>
    /// Subscribes once to download tracker state updates when the instance is not disposed.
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
    /// Detaches any active <see cref="System.ComponentModel.INotifyPropertyChanged.PropertyChanged"/> handler.
    /// </summary>
    private void DetachTrackedEntry()
    {
        if (_trackedEntry is not null)
        {
            _trackedEntry.PropertyChanged -= OnTrackedEntryPropertyChanged;
            _trackedEntry = null;
        }
    }

    /// <summary>
    /// Handles download tracker notifications and synchronizes progress for the current comic.
    /// </summary>
    /// <param name="sender">The event sender.</param>
    /// <param name="e">The event arguments.</param>
    private void OnDownloadTrackerStateChanged(object? sender, EventArgs e)
    {
        if (_comic is null)
        {
            return;
        }

        uiDispatcher.Dispatch(() => SyncDownloadState(_comic.Id));
    }

    /// <summary>
    /// Synchronizes local download status properties with <see cref="IDownloadTrackerService"/>.
    /// </summary>
    /// <param name="comicId">The comic identifier.</param>
    private void SyncDownloadState(string comicId)
    {
        var entry = downloadTracker.GetEntry(comicId);
        if (entry is not null && entry.IsDownloading)
        {
            if (!ReferenceEquals(_trackedEntry, entry))
            {
                DetachTrackedEntry();
                _trackedEntry = entry;
                _trackedEntry.PropertyChanged += OnTrackedEntryPropertyChanged;
            }

            IsDownloading = true;
            DownloadProgressPercentage = entry.ProgressPercentage;
            return;
        }

        DetachTrackedEntry();
        IsDownloading = false;
        DownloadProgressPercentage = null;

        if (entry is not null && entry.IsFailed && !string.IsNullOrWhiteSpace(entry.ErrorMessage))
        {
            ErrorMessage = entry.ErrorMessage;
        }
    }

    /// <summary>
    /// Propagates live progress percentage updates from the tracked download entry.
    /// </summary>
    /// <param name="sender">The tracked <see cref="DownloadEntryItem"/>.</param>
    /// <param name="e">The property changed arguments.</param>
    private void OnTrackedEntryPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (sender is DownloadEntryItem entry &&
            _comic is not null &&
            string.Equals(entry.ComicId, _comic.Id, StringComparison.Ordinal))
        {
            uiDispatcher.Dispatch(() =>
            {
                IsDownloading = entry.IsDownloading;
                DownloadProgressPercentage = entry.ProgressPercentage;
            });
        }
    }

    /// <summary>
    /// Formats a list of metadata values as a comma-separated string or returns a localized unavailable label.
    /// </summary>
    /// <param name="values">The metadata string list.</param>
    /// <returns>The formatted display string.</returns>
    private string FormatList(IReadOnlyList<string>? values)
    {
        return values is { Count: > 0 }
            ? string.Join(", ", values)
            : Strings.GetString("Common_Unknown");
    }

    /// <summary>
    /// Raises property-change notifications for all computed detail properties.
    /// </summary>
    private void NotifyDetailProperties()
    {
        OnPropertyChanged(nameof(HasComic));
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(Description));
        OnPropertyChanged(nameof(FormatLabel));
        OnPropertyChanged(nameof(SeriesLabel));
        OnPropertyChanged(nameof(IssueLabel));
        OnPropertyChanged(nameof(WritersLabel));
        OnPropertyChanged(nameof(ArtistsLabel));
        OnPropertyChanged(nameof(PublisherLabel));
        OnPropertyChanged(nameof(GenresLabel));
        OnPropertyChanged(nameof(TagsLabel));
        OnPropertyChanged(nameof(IsFavorite));
        OnPropertyChanged(nameof(IsAvailableOffline));
        OnPropertyChanged(nameof(ReadButtonLabel));
        OnPropertyChanged(nameof(FavoriteButtonLabel));
        OnPropertyChanged(nameof(OfflineStatusLabel));
        OnPropertyChanged(nameof(ProgressSummaryLabel));
        OnPropertyChanged(nameof(NormalizedReadingProgress));
        OnPropertyChanged(nameof(CanDownload));
        OnPropertyChanged(nameof(CanRemoveDownload));
    }
}
