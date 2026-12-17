using System.Collections.ObjectModel;
using MComic.Application.Contracts;
using MComic.Application.Services;
using MComic.Models;
using MComic.Mvvm;
using MComic.Services.Covers;
using MComic.Services.Interaction;
using MComic.Services.Localization;
using MComic.Services.Navigation;

namespace MComic.ViewModels;

/// <summary>
/// Presentation ViewModel for the local Library screen supporting search, filtering,
/// sorting, grid/list layout switching, and favorite toggling.
/// </summary>
/// <param name="catalogService">The application catalog service.</param>
/// <param name="favoriteService">The application favorite service.</param>
/// <param name="coverService">The lazy cover loading service.</param>
/// <param name="navigationService">The Shell navigation service.</param>
/// <param name="localization">The localization service.</param>
/// <param name="uiDispatcher">The UI thread dispatcher.</param>
public sealed class LibraryViewModel(
    IComicCatalogService catalogService,
    IFavoriteService favoriteService,
    IComicCoverService coverService,
    INavigationService navigationService,
    ILocalizationService localization,
    IUiDispatcher uiDispatcher) : ViewModelBase(localization)
{
    /// <summary>
    /// Backing cache of all locally known comics loaded from the catalog service.
    /// </summary>
    private readonly List<ComicCardItem> _allComics = [];

    /// <summary>
    /// Backing field for <see cref="SearchQuery"/>.
    /// </summary>
    private string _searchQuery = string.Empty;

    /// <summary>
    /// Backing field for <see cref="SelectedFilter"/>.
    /// </summary>
    private LibraryFilterOption _selectedFilter = LibraryFilterOption.All;

    /// <summary>
    /// Backing field for <see cref="SelectedSort"/>.
    /// </summary>
    private LibrarySortOption _selectedSort = LibrarySortOption.Title;

    /// <summary>
    /// Backing field for <see cref="LayoutMode"/>.
    /// </summary>
    private LibraryLayoutMode _layoutMode = LibraryLayoutMode.Grid;

    /// <summary>
    /// Backing field for <see cref="IsEmpty"/>.
    /// </summary>
    private bool _isEmpty;

    /// <summary>
    /// Cancellation token source for background cover loading.
    /// </summary>
    private CancellationTokenSource? _coverLoadCts;

    /// <summary>
    /// Gets the filtered and sorted comics displayed on screen.
    /// </summary>
    public ObservableCollection<ComicCardItem> FilteredComics { get; } = [];

    /// <summary>
    /// Gets or sets the title search query.
    /// </summary>
    public string SearchQuery
    {
        get => _searchQuery;
        set
        {
            if (SetProperty(ref _searchQuery, value ?? string.Empty))
            {
                ApplyFiltersAndSort();
            }
        }
    }

    /// <summary>
    /// Gets or sets the active library filter.
    /// </summary>
    public LibraryFilterOption SelectedFilter
    {
        get => _selectedFilter;
        set
        {
            if (SetProperty(ref _selectedFilter, value))
            {
                OnPropertyChanged(nameof(IsAllFilterSelected));
                OnPropertyChanged(nameof(IsFavoritesFilterSelected));
                OnPropertyChanged(nameof(IsDownloadedFilterSelected));
                ApplyFiltersAndSort();
            }
        }
    }

    /// <summary>
    /// Gets a value indicating whether the All filter is selected.
    /// </summary>
    public bool IsAllFilterSelected => _selectedFilter == LibraryFilterOption.All;

    /// <summary>
    /// Gets a value indicating whether the Favorites filter is selected.
    /// </summary>
    public bool IsFavoritesFilterSelected => _selectedFilter == LibraryFilterOption.Favorites;

    /// <summary>
    /// Gets a value indicating whether the Downloaded filter is selected.
    /// </summary>
    public bool IsDownloadedFilterSelected => _selectedFilter == LibraryFilterOption.Downloaded;

    /// <summary>
    /// Gets or sets the active library sort option.
    /// </summary>
    public LibrarySortOption SelectedSort
    {
        get => _selectedSort;
        set
        {
            if (SetProperty(ref _selectedSort, value))
            {
                OnPropertyChanged(nameof(SelectedSortIndex));
                ApplyFiltersAndSort();
            }
        }
    }

    /// <summary>
    /// Gets or sets the zero-based sort picker index synchronized with <see cref="SelectedSort"/>.
    /// </summary>
    public int SelectedSortIndex
    {
        get => (int)_selectedSort;
        set
        {
            if (Enum.IsDefined(typeof(LibrarySortOption), value))
            {
                SelectedSort = (LibrarySortOption)value;
            }
        }
    }

    /// <summary>
    /// Gets or sets the active grid or list layout mode.
    /// </summary>
    public LibraryLayoutMode LayoutMode
    {
        get => _layoutMode;
        set
        {
            if (SetProperty(ref _layoutMode, value))
            {
                OnPropertyChanged(nameof(IsGridLayout));
                OnPropertyChanged(nameof(IsListLayout));
                OnPropertyChanged(nameof(GridSpan));
            }
        }
    }

    /// <summary>
    /// Gets a value indicating whether grid layout is active.
    /// </summary>
    public bool IsGridLayout => _layoutMode == LibraryLayoutMode.Grid;

    /// <summary>
    /// Gets a value indicating whether list layout is active.
    /// </summary>
    public bool IsListLayout => _layoutMode == LibraryLayoutMode.List;

    /// <summary>
    /// Gets the responsive grid column span (<c>2</c> for grid mode, <c>1</c> for list mode).
    /// </summary>
    public int GridSpan => IsGridLayout ? 2 : 1;

    /// <summary>
    /// Gets a value indicating whether no comics match the current filters.
    /// </summary>
    public bool IsEmpty
    {
        get => _isEmpty;
        private set => SetProperty(ref _isEmpty, value);
    }

    /// <summary>
    /// Gets the command that loads all library comics.
    /// </summary>
    public AsyncRelayCommand LoadCommand => field ??= new AsyncRelayCommand(LoadAsync);

    /// <summary>
    /// Gets the command that toggles a comic's favorite status.
    /// </summary>
    public AsyncRelayCommand<ComicCardItem> ToggleFavoriteCommand =>
        field ??= new AsyncRelayCommand<ComicCardItem>(ToggleFavoriteAsync);

    /// <summary>
    /// Gets the command that opens Comic Details for the selected comic.
    /// </summary>
    public AsyncRelayCommand<ComicCardItem> OpenDetailsCommand =>
        field ??= new AsyncRelayCommand<ComicCardItem>(OpenDetailsAsync);

    /// <summary>
    /// Gets the command that opens the Reader for the selected comic.
    /// </summary>
    public AsyncRelayCommand<ComicCardItem> OpenReaderCommand =>
        field ??= new AsyncRelayCommand<ComicCardItem>(OpenReaderAsync);

    /// <summary>
    /// Gets the command that switches the active library filter.
    /// </summary>
    public RelayCommand<string> SetFilterCommand =>
        field ??= new RelayCommand<string>(SetFilter);

    /// <summary>
    /// Gets the command that switches the active library sort order.
    /// </summary>
    public RelayCommand<string> SetSortCommand =>
        field ??= new RelayCommand<string>(SetSort);

    /// <summary>
    /// Gets the command that toggles between grid and list layout modes.
    /// </summary>
    public RelayCommand ToggleLayoutCommand =>
        field ??= new RelayCommand(() =>
            LayoutMode = IsGridLayout ? LibraryLayoutMode.List : LibraryLayoutMode.Grid);

    /// <summary>
    /// Loads all comics from the local library and applies current search, filter, and sort state.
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

            var cards = comics.Select(dto => new ComicCardItem(dto)).ToList();

            uiDispatcher.Dispatch(() =>
            {
                _allComics.Clear();
                _allComics.AddRange(cards);
                ApplyFiltersAndSort();
            });

            StartCoverLoading(cards);
        }
        catch (OperationCanceledException)
        {
            // Ignore cancellation when leaving the screen.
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
    /// Toggles the favorite flag for the specified comic via <see cref="IFavoriteService"/>.
    /// </summary>
    /// <param name="comic">The target comic card.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A task representing the update operation.</returns>
    public async Task ToggleFavoriteAsync(ComicCardItem? comic, CancellationToken cancellationToken = default)
    {
        if (comic is null)
        {
            return;
        }

        ClearError();
        try
        {
            var updated = await favoriteService.SetFavoriteAsync(
                new SetFavoriteRequest(comic.Id, !comic.IsFavorite),
                cancellationToken).ConfigureAwait(false);

            uiDispatcher.Dispatch(() =>
            {
                comic.IsFavorite = updated.IsFavorite;
                if (SelectedFilter == LibraryFilterOption.Favorites)
                {
                    ApplyFiltersAndSort();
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
    /// Cancels background cover loading when the page disappears.
    /// </summary>
    public void CancelBackgroundWork()
    {
        CancelCoverLoading();
    }

    /// <summary>
    /// Sets the active filter from a string command parameter.
    /// </summary>
    /// <param name="filterName">The enum name of <see cref="LibraryFilterOption"/>.</param>
    private void SetFilter(string? filterName)
    {
        if (Enum.TryParse<LibraryFilterOption>(filterName, ignoreCase: true, out var filter))
        {
            SelectedFilter = filter;
        }
    }

    /// <summary>
    /// Sets the active sort option from a string command parameter.
    /// </summary>
    /// <param name="sortName">The enum name of <see cref="LibrarySortOption"/>.</param>
    private void SetSort(string? sortName)
    {
        if (Enum.TryParse<LibrarySortOption>(sortName, ignoreCase: true, out var sort))
        {
            SelectedSort = sort;
        }
    }

    /// <summary>
    /// Applies search, filter, and sort rules to <see cref="_allComics"/> and updates <see cref="FilteredComics"/>.
    /// </summary>
    private void ApplyFiltersAndSort()
    {
        IEnumerable<ComicCardItem> query = _allComics;

        if (!string.IsNullOrWhiteSpace(_searchQuery))
        {
            var term = _searchQuery.Trim();
            query = query.Where(comic =>
                comic.Title.Contains(term, StringComparison.CurrentCultureIgnoreCase));
        }

        query = _selectedFilter switch
        {
            LibraryFilterOption.Favorites => query.Where(comic => comic.IsFavorite),
            LibraryFilterOption.Downloaded => query.Where(comic => comic.IsAvailableOffline),
            _ => query,
        };

        query = _selectedSort switch
        {
            LibrarySortOption.RecentlyAdded => query.OrderByDescending(comic => comic.CreatedAt)
                .ThenBy(comic => comic.Title, StringComparer.CurrentCultureIgnoreCase),
            LibrarySortOption.RecentlyRead => query.OrderByDescending(comic => comic.LastReadAt ?? DateTimeOffset.MinValue)
                .ThenBy(comic => comic.Title, StringComparer.CurrentCultureIgnoreCase),
            _ => query.OrderBy(comic => comic.Title, StringComparer.CurrentCultureIgnoreCase),
        };

        var results = query.ToList();
        FilteredComics.Clear();
        foreach (var item in results)
        {
            FilteredComics.Add(item);
        }

        IsEmpty = FilteredComics.Count == 0;
    }

    /// <summary>
    /// Opens Comic Details for the selected comic.
    /// </summary>
    /// <param name="comic">The selected comic card.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task representing navigation.</returns>
    private Task OpenDetailsAsync(ComicCardItem? comic, CancellationToken cancellationToken)
    {
        return comic is null
            ? Task.CompletedTask
            : navigationService.OpenComicDetailsAsync(comic.Id, cancellationToken);
    }

    /// <summary>
    /// Opens the Comic Reader for the selected comic.
    /// </summary>
    /// <param name="comic">The selected comic card.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task representing navigation.</returns>
    private Task OpenReaderAsync(ComicCardItem? comic, CancellationToken cancellationToken)
    {
        return comic is null
            ? Task.CompletedTask
            : navigationService.OpenReaderAsync(comic.Id, cancellationToken);
    }

    /// <summary>
    /// Starts non-blocking lazy cover loading for the loaded library items.
    /// </summary>
    /// <param name="cards">The comic cards.</param>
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
    /// Cancels and disposes any active cover loading operation.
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
}
