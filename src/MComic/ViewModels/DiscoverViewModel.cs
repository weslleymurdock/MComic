using System.Collections.ObjectModel;
using System.Text.RegularExpressions;
using MComic.Application.Abstractions.Providers;
using MComic.Application.Contracts;
using MComic.Application.Services;
using MComic.Infrastructure.Providers.GoogleDrive;
using MComic.Models;
using MComic.Mvvm;
using MComic.Services.Covers;
using MComic.Services.Downloads;
using MComic.Services.Interaction;
using MComic.Services.Localization;
using MComic.Services.Navigation;
using MComic.Services.Providers;

namespace MComic.ViewModels;

/// <summary>
/// Presentation ViewModel for the Discover screen enabling exploration of public Google Drive comic folders
/// through the provider-independent <see cref="IComicDiscoveryService"/>.
/// </summary>
/// <param name="discoveryService">The application comic discovery service.</param>
/// <param name="downloadTracker">The download tracker delegating to <see cref="IComicDownloadService"/>.</param>
/// <param name="coverService">The lazy cover loading service.</param>
/// <param name="navigationService">The Shell navigation service.</param>
/// <param name="dialogService">The dialog and accessibility announcement service.</param>
/// <param name="providerConfigurationStatus">The provider configuration status service.</param>
/// <param name="localization">The localization service.</param>
/// <param name="uiDispatcher">The UI thread dispatcher.</param>
/// <param name="providerStateService">Optional provider state service supplying registered providers, capabilities, and input validation.</param>
public sealed partial class DiscoverViewModel(
    IComicDiscoveryService discoveryService,
    IDownloadTrackerService downloadTracker,
    IComicCoverService coverService,
    INavigationService navigationService,
    IDialogService dialogService,
    IProviderConfigurationStatusService providerConfigurationStatus,
    ILocalizationService localization,
    IUiDispatcher uiDispatcher,
    IComicProviderStateService? providerStateService = null) : ViewModelBase(localization)
{
    /// <summary>
    /// Backing field for <see cref="SelectedProvider"/>.
    /// </summary>
    private ProviderCardItem? _selectedProvider;

    /// <summary>
    /// Backing field for <see cref="FolderUrl"/>.
    /// </summary>
    private string _folderUrl = string.Empty;

    /// <summary>
    /// Backing field for <see cref="ValidationError"/>.
    /// </summary>
    private string? _validationError;

    /// <summary>
    /// Backing field for <see cref="HasSearched"/>.
    /// </summary>
    private bool _hasSearched;

    /// <summary>
    /// Backing field for <see cref="StatusMessage"/>.
    /// </summary>
    private string? _statusMessage;

    /// <summary>
    /// Cancellation token source for background cover loading.
    /// </summary>
    private CancellationTokenSource? _coverLoadCts;

    /// <summary>
    /// Gets the registered content providers available for discovery selection.
    /// </summary>
    public ObservableCollection<ProviderCardItem> AvailableProviders { get; } = [];

    /// <summary>
    /// Gets or sets the currently selected content provider for discovery.
    /// </summary>
    public ProviderCardItem? SelectedProvider
    {
        get => _selectedProvider;
        set
        {
            if (SetProperty(ref _selectedProvider, value))
            {
                foreach (var item in AvailableProviders)
                {
                    item.IsSelected = ReferenceEquals(item, value);
                }

                OnPropertyChanged(nameof(SelectedProviderId));
                OnPropertyChanged(nameof(IsSelectedProviderDisabled));
                OnPropertyChanged(nameof(ShowConfigurationNotice));
                ValidationError = null;
            }
        }
    }

    /// <summary>
    /// Gets the effective provider identifier used for discovery requests.
    /// </summary>
    public string SelectedProviderId =>
        _selectedProvider?.ProviderId ?? GoogleDriveProviderConstants.ProviderId;

    /// <summary>
    /// Gets a value indicating whether the currently selected provider is disabled in Settings.
    /// </summary>
    public bool IsSelectedProviderDisabled =>
        _selectedProvider is { IsEnabled: false };

    /// <summary>
    /// Gets a value indicating whether a configuration notice should be displayed for the active provider.
    /// </summary>
    public bool ShowConfigurationNotice =>
        _selectedProvider is not null
            ? _selectedProvider.RequiresConfigurationNotice
            : !providerConfigurationStatus.IsGoogleDriveApiKeyConfigured;

    /// <summary>
    /// Gets a value indicating whether at least one registered provider is shown in the selector.
    /// </summary>
    public bool HasAvailableProviders => AvailableProviders.Count > 0;

    /// <summary>
    /// Gets the discovered collections from the entered Google Drive folder.
    /// </summary>
    public ObservableCollection<CollectionCardItem> DiscoveredCollections { get; } = [];

    /// <summary>
    /// Gets the discovered comics from the entered or selected collection.
    /// </summary>
    public ObservableCollection<ComicCardItem> DiscoveredComics { get; } = [];

    /// <summary>
    /// Gets or sets the user-entered public Google Drive folder URL or identifier.
    /// </summary>
    public string FolderUrl
    {
        get => _folderUrl;
        set
        {
            if (SetProperty(ref _folderUrl, value ?? string.Empty))
            {
                ValidationError = null;
            }
        }
    }

    /// <summary>
    /// Gets the localized input validation error, if any.
    /// </summary>
    public string? ValidationError
    {
        get => _validationError;
        private set
        {
            if (SetProperty(ref _validationError, value))
            {
                OnPropertyChanged(nameof(HasValidationError));
            }
        }
    }

    /// <summary>
    /// Gets a value indicating whether an input validation error is active.
    /// </summary>
    public bool HasValidationError => !string.IsNullOrWhiteSpace(_validationError);

    /// <summary>
    /// Gets a value indicating whether at least one discovery request has been submitted.
    /// </summary>
    public bool HasSearched
    {
        get => _hasSearched;
        private set
        {
            if (SetProperty(ref _hasSearched, value))
            {
                OnPropertyChanged(nameof(ShowInitialEmptyState));
                OnPropertyChanged(nameof(ShowNoResultsState));
            }
        }
    }

    /// <summary>
    /// Gets a value indicating whether the initial empty state should be displayed.
    /// </summary>
    public bool ShowInitialEmptyState => !_hasSearched && !HasError && !IsBusy;

    /// <summary>
    /// Gets a value indicating whether a completed search returned no comics or collections.
    /// </summary>
    public bool ShowNoResultsState =>
        _hasSearched && !IsBusy && !HasError && DiscoveredComics.Count == 0 && DiscoveredCollections.Count == 0;

    /// <summary>
    /// Gets a value indicating whether discovered collections are available.
    /// </summary>
    public bool HasDiscoveredCollections => DiscoveredCollections.Count > 0;

    /// <summary>
    /// Gets a value indicating whether discovered comics are available.
    /// </summary>
    public bool HasDiscoveredComics => DiscoveredComics.Count > 0;

    /// <summary>
    /// Gets a value indicating whether the Google Drive API key is configured.
    /// </summary>
    public bool IsGoogleDriveApiKeyConfigured => providerConfigurationStatus.IsGoogleDriveApiKeyConfigured;

    /// <summary>
    /// Gets the optional transient status notification message (for example, when a download starts).
    /// </summary>
    public string? StatusMessage
    {
        get => _statusMessage;
        private set
        {
            if (SetProperty(ref _statusMessage, value))
            {
                OnPropertyChanged(nameof(HasStatusMessage));
            }
        }
    }

    /// <summary>
    /// Gets a value indicating whether <see cref="StatusMessage"/> is non-empty.
    /// </summary>
    public bool HasStatusMessage => !string.IsNullOrWhiteSpace(_statusMessage);

    /// <summary>
    /// Gets the command that selects an active content provider for discovery.
    /// </summary>
    public RelayCommand<ProviderCardItem> SelectProviderCommand =>
        field ??= new RelayCommand<ProviderCardItem>(SelectProvider);

    /// <summary>
    /// Gets the command that validates the input URL and discovers collections and comics.
    /// </summary>
    public AsyncRelayCommand DiscoverCommand => field ??= new AsyncRelayCommand(DiscoverAsync);

    /// <summary>
    /// Gets the command that explores comics inside a discovered nested collection.
    /// </summary>
    public AsyncRelayCommand<CollectionCardItem> SelectCollectionCommand =>
        field ??= new AsyncRelayCommand<CollectionCardItem>(ExploreCollectionAsync);

    /// <summary>
    /// Gets the command that opens Comic Details for a discovered comic.
    /// </summary>
    public AsyncRelayCommand<ComicCardItem> OpenDetailsCommand =>
        field ??= new AsyncRelayCommand<ComicCardItem>(OpenDetailsAsync);

    /// <summary>
    /// Gets the command that starts downloading a discovered comic for offline reading.
    /// </summary>
    public AsyncRelayCommand<ComicCardItem> DownloadComicCommand =>
        field ??= new AsyncRelayCommand<ComicCardItem>(DownloadComicAsync);

    /// <summary>
    /// Refreshes registered content providers and their current availability from <see cref="IComicProviderStateService"/>.
    /// </summary>
    public void RefreshProviders()
    {
        if (providerStateService is null)
        {
            return;
        }

        var previousId = _selectedProvider?.ProviderId;
        var descriptors = providerStateService.GetProviderDescriptors();

        AvailableProviders.Clear();
        ProviderCardItem? nextSelection = null;

        foreach (var descriptor in descriptors)
        {
            var card = new ProviderCardItem(descriptor, Strings);
            AvailableProviders.Add(card);

            if (previousId is not null &&
                string.Equals(card.ProviderId, previousId, StringComparison.OrdinalIgnoreCase))
            {
                nextSelection = card;
            }
        }

        nextSelection ??= AvailableProviders.FirstOrDefault(p => p.IsAvailable)
            ?? AvailableProviders.FirstOrDefault();

        SelectedProvider = nextSelection;
        OnPropertyChanged(nameof(HasAvailableProviders));

        if (string.IsNullOrWhiteSpace(FolderUrl) &&
            !string.IsNullOrWhiteSpace(nextSelection?.PublicLinkInput))
        {
            FolderUrl = nextSelection.PublicLinkInput;
        }
    }

    /// <summary>
    /// Validates <see cref="FolderUrl"/> and executes collection and comic discovery via <see cref="IComicDiscoveryService"/>.
    /// </summary>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A task representing the discovery operation.</returns>
    public async Task DiscoverAsync(CancellationToken cancellationToken = default)
    {
        ClearError();
        StatusMessage = null;
        ValidationError = null;

        var providerId = SelectedProviderId;
        if (providerStateService is not null && !providerStateService.IsProviderEnabled(providerId))
        {
            ValidationError = Strings.GetString("Discover_ProviderDisabledError");
            dialogService.Announce(ValidationError);
            return;
        }

        var trimmed = FolderUrl.Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            ValidationError = Strings.GetString("Discover_ValidationEmptyUrl");
            dialogService.Announce(ValidationError);
            return;
        }

        var isValid = providerStateService is not null
            ? providerStateService.ValidatePublicLink(providerId, trimmed)
            : IsValidPublicGoogleDriveInput(trimmed);

        if (!isValid)
        {
            ValidationError = Strings.GetString("Discover_ValidationInvalidUrl");
            dialogService.Announce(ValidationError);
            return;
        }

        IsBusy = true;
        CancelCoverLoading();

        try
        {
            var collectionsResponse = await discoveryService.DiscoverCollectionsAsync(
                new GetCollectionsRequest(providerId, trimmed),
                cancellationToken).ConfigureAwait(false);

            var comicsResponse = await discoveryService.DiscoverComicsAsync(
                new DiscoverComicsRequest(providerId, trimmed),
                cancellationToken).ConfigureAwait(false);

            var collections = collectionsResponse.Collections
                .Select(CollectionCardItem.FromDto)
                .ToList();
            var comics = comicsResponse.Comics
                .Select(dto => new ComicCardItem(dto))
                .ToList();

            uiDispatcher.Dispatch(() =>
            {
                DiscoveredCollections.Clear();
                foreach (var collection in collections)
                {
                    DiscoveredCollections.Add(collection);
                }

                DiscoveredComics.Clear();
                foreach (var comic in comics)
                {
                    DiscoveredComics.Add(comic);
                }

                HasSearched = true;
                NotifyCollectionFlags();
            });

            StartCoverLoading(comics);
        }
        catch (OperationCanceledException)
        {
            // Ignore cancellation.
        }
        catch (Exception ex)
        {
            uiDispatcher.Dispatch(() =>
            {
                ErrorMessage = MapExceptionToMessage(ex);
                HasSearched = true;
                NotifyCollectionFlags();
            });
        }
        finally
        {
            uiDispatcher.Dispatch(() => IsBusy = false);
        }
    }

    /// <summary>
    /// Explores comics inside a specific discovered nested collection.
    /// </summary>
    /// <param name="collection">The selected collection card.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A task representing the discovery operation.</returns>
    public async Task ExploreCollectionAsync(
        CollectionCardItem? collection,
        CancellationToken cancellationToken = default)
    {
        if (collection is null || string.IsNullOrWhiteSpace(collection.SourceResourceId))
        {
            return;
        }

        var providerId = string.IsNullOrWhiteSpace(collection.ProviderId)
            ? GoogleDriveProviderConstants.ProviderId
            : collection.ProviderId;

        IsBusy = true;
        ClearError();
        CancelCoverLoading();

        try
        {
            var response = await discoveryService.DiscoverComicsAsync(
                new DiscoverComicsRequest(providerId, collection.SourceResourceId),
                cancellationToken).ConfigureAwait(false);

            var comics = response.Comics.Select(dto => new ComicCardItem(dto)).ToList();

            uiDispatcher.Dispatch(() =>
            {
                DiscoveredComics.Clear();
                foreach (var comic in comics)
                {
                    DiscoveredComics.Add(comic);
                }

                HasSearched = true;
                NotifyCollectionFlags();
            });

            StartCoverLoading(comics);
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
    /// Cancels background cover loading when leaving the screen.
    /// </summary>
    public void CancelBackgroundWork()
    {
        CancelCoverLoading();
    }

    /// <summary>
    /// Validates whether the input string is a valid public Google Drive URL or raw folder identifier.
    /// </summary>
    /// <param name="input">The trimmed user input.</param>
    /// <returns><see langword="true"/> if valid; otherwise, <see langword="false"/>.</returns>
    public static bool IsValidPublicGoogleDriveInput(string input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return false;
        }

        if (Uri.TryCreate(input, UriKind.Absolute, out var uri))
        {
            var isHttp = uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp;
            var isGoogleDriveHost =
                uri.Host.Equals("drive.google.com", StringComparison.OrdinalIgnoreCase) ||
                uri.Host.Equals("drive.usercontent.google.com", StringComparison.OrdinalIgnoreCase);
            return isHttp && isGoogleDriveHost;
        }

        return RawDriveIdRegex().IsMatch(input);
    }

    /// <summary>
    /// Selects a content provider and pre-fills its optional default public link when the input box is empty.
    /// </summary>
    /// <param name="provider">The selected provider card.</param>
    private void SelectProvider(ProviderCardItem? provider)
    {
        if (provider is null)
        {
            return;
        }

        SelectedProvider = provider;
        if (string.IsNullOrWhiteSpace(FolderUrl) && !string.IsNullOrWhiteSpace(provider.PublicLinkInput))
        {
            FolderUrl = provider.PublicLinkInput;
        }
    }

    /// <summary>
    /// Navigates to Comic Details for a discovered comic.
    /// </summary>
    /// <param name="comic">The selected comic.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task representing navigation.</returns>
    private Task OpenDetailsAsync(ComicCardItem? comic, CancellationToken cancellationToken)
    {
        return comic is null
            ? Task.CompletedTask
            : navigationService.OpenComicDetailsAsync(comic.Id, cancellationToken);
    }

    /// <summary>
    /// Initiates an offline download for a discovered comic through <see cref="IDownloadTrackerService"/>.
    /// </summary>
    /// <param name="comic">The target comic.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task representing the download trigger.</returns>
    private async Task DownloadComicAsync(ComicCardItem? comic, CancellationToken cancellationToken)
    {
        if (comic is null)
        {
            return;
        }

        StatusMessage = Strings.Format("Discover_DownloadStarted", comic.Title);
        dialogService.Announce(StatusMessage);

        await downloadTracker.StartDownloadAsync(comic.Id, comic.Title, overwriteExisting: false, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Starts non-blocking lazy cover loading for discovered comics.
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
    /// Cancels any active cover loading operation.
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
    /// Raises property-change notifications for collection visibility flags.
    /// </summary>
    private void NotifyCollectionFlags()
    {
        OnPropertyChanged(nameof(HasDiscoveredCollections));
        OnPropertyChanged(nameof(HasDiscoveredComics));
        OnPropertyChanged(nameof(ShowInitialEmptyState));
        OnPropertyChanged(nameof(ShowNoResultsState));
    }

    /// <summary>
    /// Matches valid raw Google Drive resource identifiers.
    /// </summary>
    /// <returns>The compiled regular expression.</returns>
    [GeneratedRegex("^[A-Za-z0-9_-]{3,128}$", RegexOptions.CultureInvariant)]
    private static partial Regex RawDriveIdRegex();
}
