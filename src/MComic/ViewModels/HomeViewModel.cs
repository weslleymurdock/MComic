using System.Collections.ObjectModel;
using MComic.Application.Services;
using MComic.Models;
using MComic.Mvvm;
using MComic.Services.Covers;
using MComic.Services.Interaction;
using MComic.Services.Localization;
using MComic.Services.Navigation;

namespace MComic.ViewModels;

/// <summary>
/// Presentation ViewModel for the Home screen displaying continue-reading, recent comics,
/// recently added items, favorites, and available collections.
/// </summary>
/// <param name="catalogService">The application catalog service.</param>
/// <param name="coverService">The lazy cover image loading service.</param>
/// <param name="navigationService">The Shell navigation service.</param>
/// <param name="localization">The localization service.</param>
/// <param name="uiDispatcher">The UI thread dispatcher.</param>
public sealed class HomeViewModel(
    IComicCatalogService catalogService,
    IComicCoverService coverService,
    INavigationService navigationService,
    ILocalizationService localization,
    IUiDispatcher uiDispatcher) : ViewModelBase(localization)
{
    /// <summary>
    /// Maximum number of comic cards displayed per horizontal home shelf.
    /// </summary>
    private const int MaxShelfItems = 12;

    /// <summary>
    /// Backing field for <see cref="IsEmpty"/>.
    /// </summary>
    private bool _isEmpty;

    /// <summary>
    /// Cancellation token source for background cover loading.
    /// </summary>
    private CancellationTokenSource? _coverLoadCts;

    /// <summary>
    /// Gets the comics currently in progress for quick resumption.
    /// </summary>
    public ObservableCollection<ComicCardItem> ContinueReading { get; } = [];

    /// <summary>
    /// Gets the most recently added comics in the local library.
    /// </summary>
    public ObservableCollection<ComicCardItem> RecentlyAdded { get; } = [];

    /// <summary>
    /// Gets the most recently read comics.
    /// </summary>
    public ObservableCollection<ComicCardItem> RecentComics { get; } = [];

    /// <summary>
    /// Gets the user's favorite comics.
    /// </summary>
    public ObservableCollection<ComicCardItem> Favorites { get; } = [];

    /// <summary>
    /// Gets the available comic collections stored in the library.
    /// </summary>
    public ObservableCollection<CollectionCardItem> Collections { get; } = [];

    /// <summary>
    /// Gets a value indicating whether the home screen has no comics and no collections.
    /// </summary>
    public bool IsEmpty
    {
        get => _isEmpty;
        private set => SetProperty(ref _isEmpty, value);
    }

    /// <summary>
    /// Gets a value indicating whether the Continue Reading section has items.
    /// </summary>
    public bool HasContinueReading => ContinueReading.Count > 0;

    /// <summary>
    /// Gets a value indicating whether the Recently Added section has items.
    /// </summary>
    public bool HasRecentlyAdded => RecentlyAdded.Count > 0;

    /// <summary>
    /// Gets a value indicating whether the Recent Comics section has items.
    /// </summary>
    public bool HasRecentComics => RecentComics.Count > 0;

    /// <summary>
    /// Gets a value indicating whether the Favorites section has items.
    /// </summary>
    public bool HasFavorites => Favorites.Count > 0;

    /// <summary>
    /// Gets a value indicating whether the Collections section has items.
    /// </summary>
    public bool HasCollections => Collections.Count > 0;

    /// <summary>
    /// Gets the command that reloads all home screen sections.
    /// </summary>
    public AsyncRelayCommand LoadCommand => field ??= new AsyncRelayCommand(LoadAsync);

    /// <summary>
    /// Gets the command that opens the Comic Details page for the selected comic.
    /// </summary>
    public AsyncRelayCommand<ComicCardItem> OpenDetailsCommand =>
        field ??= new AsyncRelayCommand<ComicCardItem>(OpenDetailsAsync);

    /// <summary>
    /// Gets the command that opens the Reader directly for resuming a comic.
    /// </summary>
    public AsyncRelayCommand<ComicCardItem> ResumeReadingCommand =>
        field ??= new AsyncRelayCommand<ComicCardItem>(ResumeReadingAsync);

    /// <summary>
    /// Gets the command that switches to the Discover tab.
    /// </summary>
    public AsyncRelayCommand GoToDiscoverCommand =>
        field ??= new AsyncRelayCommand(ct => navigationService.SwitchToTabAsync(AppRoutes.Discover, ct));

    /// <summary>
    /// Loads home screen shelves from persisted library data using a single catalog fetch.
    /// </summary>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A task representing the asynchronous load operation.</returns>
    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        ClearError();
        CancelCoverLoading();

        try
        {
            var comics = await catalogService.GetLibraryComicsAsync(cancellationToken)
                .ConfigureAwait(false);
            var collectionsResponse = await catalogService.GetCollectionsAsync(cancellationToken)
                .ConfigureAwait(false);

            var cards = comics.Select(dto => new ComicCardItem(dto)).ToList();

            var continueReading = cards
                .Where(card => card.HasStarted && !card.IsCompleted)
                .OrderByDescending(card => card.LastReadAt ?? DateTimeOffset.MinValue)
                .Take(MaxShelfItems)
                .ToList();

            var recentlyAdded = cards
                .OrderByDescending(card => card.CreatedAt)
                .Take(MaxShelfItems)
                .ToList();

            var recentComics = cards
                .Where(card => card.HasStarted)
                .OrderByDescending(card => card.LastReadAt ?? DateTimeOffset.MinValue)
                .Take(MaxShelfItems)
                .ToList();

            var favorites = cards
                .Where(card => card.IsFavorite)
                .OrderBy(card => card.Title, StringComparer.CurrentCultureIgnoreCase)
                .Take(MaxShelfItems)
                .ToList();

            var collections = collectionsResponse.Collections
                .Select(CollectionCardItem.FromDto)
                .ToList();

            uiDispatcher.Dispatch(() =>
            {
                ReplaceItems(ContinueReading, continueReading);
                ReplaceItems(RecentlyAdded, recentlyAdded);
                ReplaceItems(RecentComics, recentComics);
                ReplaceItems(Favorites, favorites);
                ReplaceItems(Collections, collections);

                NotifySectionFlags();
                IsEmpty = cards.Count == 0 && collections.Count == 0;
            });

            var uniqueVisibleCards = continueReading
                .Concat(recentlyAdded)
                .Concat(recentComics)
                .Concat(favorites)
                .DistinctBy(card => card.Id)
                .ToList();

            StartCoverLoading(uniqueVisibleCards);
        }
        catch (OperationCanceledException)
        {
            // Ignore expected cancellation when leaving the screen.
        }
        catch (Exception ex)
        {
            uiDispatcher.Dispatch(() =>
            {
                ErrorMessage = MapExceptionToMessage(ex);
            });
        }
        finally
        {
            uiDispatcher.Dispatch(() => IsBusy = false);
        }
    }

    /// <summary>
    /// Cancels any background cover loading tasks when the screen disappears.
    /// </summary>
    public void CancelBackgroundWork()
    {
        CancelCoverLoading();
    }

    /// <summary>
    /// Navigates to the Comic Details screen for the given comic card.
    /// </summary>
    /// <param name="comic">The selected comic card.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task representing the navigation operation.</returns>
    private Task OpenDetailsAsync(ComicCardItem? comic, CancellationToken cancellationToken)
    {
        if (comic is null)
        {
            return Task.CompletedTask;
        }

        return navigationService.OpenComicDetailsAsync(comic.Id, cancellationToken);
    }

    /// <summary>
    /// Navigates directly to the Comic Reader screen for the given comic card.
    /// </summary>
    /// <param name="comic">The selected comic card.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task representing the navigation operation.</returns>
    private Task ResumeReadingAsync(ComicCardItem? comic, CancellationToken cancellationToken)
    {
        if (comic is null)
        {
            return Task.CompletedTask;
        }

        return navigationService.OpenReaderAsync(comic.Id, cancellationToken);
    }

    /// <summary>
    /// Starts asynchronous, non-blocking cover loading for visible cards.
    /// </summary>
    /// <param name="cards">The cards whose covers should be fetched.</param>
    private void StartCoverLoading(IReadOnlyList<ComicCardItem> cards)
    {
        var cts = new CancellationTokenSource();
        _coverLoadCts = cts;
        var token = cts.Token;

        _ = Task.Run(async () =>
        {
            foreach (var card in cards)
            {
                if (token.IsCancellationRequested)
                {
                    break;
                }

                if (string.IsNullOrWhiteSpace(card.CoverResourceId) || card.HasCover)
                {
                    continue;
                }

                try
                {
                    var bytes = await coverService.GetCoverBytesAsync(
                        card.ProviderId,
                        card.CoverResourceId,
                        token).ConfigureAwait(false);

                    if (bytes is { Length: > 0 } && !token.IsCancellationRequested)
                    {
                        uiDispatcher.Dispatch(() => card.CoverBytes = bytes);
                    }
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch
                {
                    // Non-critical cover load failure; leave placeholder visible without unobserved task faults.
                }
            }
        }, token);
    }

    /// <summary>
    /// Cancels and disposes any active cover loading token source.
    /// </summary>
    private void CancelCoverLoading()
    {
        var previous = Interlocked.Exchange(ref _coverLoadCts, null);
        if (previous is not null)
        {
            previous.Cancel();
            previous.Dispose();
        }
    }

    /// <summary>
    /// Replaces all items in an <see cref="ObservableCollection{T}"/>.
    /// </summary>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="target">The destination observable collection.</param>
    /// <param name="source">The new items.</param>
    private static void ReplaceItems<T>(ObservableCollection<T> target, IReadOnlyList<T> source)
    {
        target.Clear();
        foreach (var item in source)
        {
            target.Add(item);
        }
    }

    /// <summary>
    /// Raises property-change notifications for section visibility flags.
    /// </summary>
    private void NotifySectionFlags()
    {
        OnPropertyChanged(nameof(HasContinueReading));
        OnPropertyChanged(nameof(HasRecentlyAdded));
        OnPropertyChanged(nameof(HasRecentComics));
        OnPropertyChanged(nameof(HasFavorites));
        OnPropertyChanged(nameof(HasCollections));
    }
}
