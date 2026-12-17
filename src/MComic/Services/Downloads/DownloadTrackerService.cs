using System.Collections.Concurrent;
using MComic.Application.Contracts;
using MComic.Application.Exceptions;
using MComic.Application.Services;
using MComic.Models;
using MComic.Services.Interaction;
using MComic.Services.Localization;

namespace MComic.Services.Downloads;

/// <summary>
/// Coordinates UI-facing progress tracking, cancellation, and retry for comic downloads
/// backed by <see cref="IComicDownloadService"/>.
/// </summary>
/// <param name="downloadService">The application service executing comic downloads.</param>
/// <param name="localization">The localization service for user-facing error messages.</param>
/// <param name="uiDispatcher">The UI thread dispatcher for observable state updates.</param>
public sealed class DownloadTrackerService(
    IComicDownloadService downloadService,
    ILocalizationService localization,
    IUiDispatcher uiDispatcher) : IDownloadTrackerService
{
    /// <summary>
    /// Maps comic identifiers to active download contexts.
    /// </summary>
    private readonly ConcurrentDictionary<string, ActiveDownloadContext> _active = new(StringComparer.Ordinal);

    /// <summary>
    /// Maps comic identifiers to recently failed download entries.
    /// </summary>
    private readonly ConcurrentDictionary<string, DownloadEntryItem> _failed = new(StringComparer.Ordinal);

    /// <inheritdoc />
    public event EventHandler? StateChanged;

    /// <inheritdoc />
    public IReadOnlyList<DownloadEntryItem> ActiveDownloads =>
        _active.Values.Select(context => context.Entry).ToList().AsReadOnly();

    /// <inheritdoc />
    public IReadOnlyList<DownloadEntryItem> FailedDownloads =>
        _failed.Values.ToList().AsReadOnly();

    /// <inheritdoc />
    public DownloadEntryItem? GetEntry(string comicId)
    {
        if (string.IsNullOrWhiteSpace(comicId))
        {
            return null;
        }

        if (_active.TryGetValue(comicId, out var activeContext))
        {
            return activeContext.Entry;
        }

        return _failed.TryGetValue(comicId, out var failedEntry) ? failedEntry : null;
    }

    /// <inheritdoc />
    public async Task StartDownloadAsync(
        string comicId,
        string title,
        bool overwriteExisting = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(comicId);
        ArgumentException.ThrowIfNullOrWhiteSpace(title);

        if (_active.TryGetValue(comicId, out var existing))
        {
            await existing.Task.ConfigureAwait(false);
            return;
        }

        _failed.TryRemove(comicId, out _);

        var entry = new DownloadEntryItem(comicId, title, DownloadItemStatus.Downloading);
        var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var context = new ActiveDownloadContext(entry, linkedCts, completion.Task);

        if (!_active.TryAdd(comicId, context))
        {
            linkedCts.Dispose();
            if (_active.TryGetValue(comicId, out var concurrent))
            {
                await concurrent.Task.ConfigureAwait(false);
            }

            return;
        }

        NotifyStateChanged();

        try
        {
            await ExecuteDownloadCoreAsync(comicId, entry, overwriteExisting, linkedCts)
                .ConfigureAwait(false);
        }
        finally
        {
            completion.TrySetResult();
        }
    }

    /// <inheritdoc />
    public void CancelDownload(string comicId)
    {
        if (string.IsNullOrWhiteSpace(comicId))
        {
            return;
        }

        if (_active.TryGetValue(comicId, out var context))
        {
            try
            {
                context.CancellationTokenSource.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // Download already finished.
            }
        }
    }

    /// <inheritdoc />
    public async Task RetryDownloadAsync(string comicId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(comicId))
        {
            return;
        }

        if (!_failed.TryRemove(comicId, out var failedEntry))
        {
            return;
        }

        NotifyStateChanged();
        await StartDownloadAsync(comicId, failedEntry.Title, overwriteExisting: false, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public void DismissFailedDownload(string comicId)
    {
        if (string.IsNullOrWhiteSpace(comicId))
        {
            return;
        }

        if (_failed.TryRemove(comicId, out _))
        {
            NotifyStateChanged();
        }
    }

    /// <summary>
    /// Executes the underlying application download service and updates tracked observable state.
    /// </summary>
    /// <param name="comicId">The comic identifier.</param>
    /// <param name="entry">The observable download entry.</param>
    /// <param name="overwriteExisting">Whether existing local files may be overwritten.</param>
    /// <param name="cts">The cancellation token source owning this download's lifetime.</param>
    /// <returns>A task representing the download execution.</returns>
    private async Task ExecuteDownloadCoreAsync(
        string comicId,
        DownloadEntryItem entry,
        bool overwriteExisting,
        CancellationTokenSource cts)
    {
        var progressReporter = new Progress<DownloadProgress>(progress =>
        {
            uiDispatcher.Dispatch(() =>
            {
                entry.BytesDownloaded = progress.BytesDownloaded;
                entry.TotalBytes = progress.TotalBytes;
                entry.ProgressPercentage = progress.Percentage;
            });
        });

        try
        {
            var result = await downloadService.DownloadComicAsync(
                new DownloadComicRequest(comicId, overwriteExisting),
                progressReporter,
                cts.Token).ConfigureAwait(false);

            uiDispatcher.Dispatch(() =>
            {
                entry.ProgressPercentage = 100.0;
                entry.TotalBytes = result.Content.FileInfo.FileSizeBytes;
                entry.Status = DownloadItemStatus.Completed;
            });
        }
        catch (OperationCanceledException)
        {
            uiDispatcher.Dispatch(() =>
            {
                entry.Status = DownloadItemStatus.Canceled;
            });
        }
        catch (Exception ex)
        {
            var localizedError = MapDownloadException(ex);
            uiDispatcher.Dispatch(() =>
            {
                entry.ErrorMessage = localizedError;
                entry.Status = DownloadItemStatus.Failed;
            });
            _failed[comicId] = entry;
        }
        finally
        {
            _active.TryRemove(comicId, out _);
            cts.Dispose();
            NotifyStateChanged();
        }
    }

    /// <summary>
    /// Maps a download exception to a localized user-facing error message.
    /// </summary>
    /// <param name="exception">The download exception.</param>
    /// <returns>The localized error message.</returns>
    private string MapDownloadException(Exception exception)
    {
        return exception switch
        {
            ProviderAccessException => localization.GetString("Common_ErrorProviderAccess"),
            NotFoundException => localization.GetString("Common_ErrorNotFound"),
            ValidationException => localization.GetString("Common_ErrorValidation"),
            _ => localization.GetString("Common_ErrorUnexpected"),
        };
    }

    /// <summary>
    /// Raises <see cref="StateChanged"/> on the UI dispatcher.
    /// </summary>
    private void NotifyStateChanged()
    {
        uiDispatcher.Dispatch(() => StateChanged?.Invoke(this, EventArgs.Empty));
    }

    /// <summary>
    /// Encapsulates the runtime state of an active tracked download.
    /// </summary>
    /// <param name="Entry">The observable download entry.</param>
    /// <param name="CancellationTokenSource">The cancellation token source for canceling the download.</param>
    /// <param name="Task">The in-flight download task.</param>
    private sealed record ActiveDownloadContext(
        DownloadEntryItem Entry,
        CancellationTokenSource CancellationTokenSource,
        Task Task);
}
