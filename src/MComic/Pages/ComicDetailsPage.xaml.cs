using MComic.Services.Navigation;
using MComic.ViewModels;
using UraniumUI.Pages;

namespace MComic.Pages;

/// <summary>
/// Displays detailed comic metadata and actions backed by <see cref="ComicDetailsViewModel"/>.
/// </summary>
public partial class ComicDetailsPage : UraniumContentPage, IQueryAttributable
{
    /// <summary>
    /// The injected presentation ViewModel.
    /// </summary>
    private readonly ComicDetailsViewModel _viewModel;

    /// <summary>
    /// The comic identifier received via trim-safe Shell query navigation.
    /// </summary>
    private string? _comicId;

    /// <summary>
    /// Cancellation token source scoping asynchronous detail loads to the active appearing lifecycle.
    /// </summary>
    private CancellationTokenSource? _appearingCts;

    /// <summary>
    /// Initializes a new instance of the <see cref="ComicDetailsPage"/> class.
    /// </summary>
    /// <param name="viewModel">The injected <see cref="ComicDetailsViewModel"/>.</param>
    public ComicDetailsPage(ComicDetailsViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        BindingContext = viewModel;
    }

    /// <inheritdoc />
    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (query.TryGetValue(AppRoutes.ComicIdParameter, out var rawValue) &&
            rawValue is string encodedId &&
            !string.IsNullOrWhiteSpace(encodedId))
        {
            _comicId = Uri.UnescapeDataString(encodedId);
        }
    }

    /// <inheritdoc />
    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (string.IsNullOrWhiteSpace(_comicId))
        {
            return;
        }

        var cts = ReplaceAppearingCts();
        try
        {
            await _viewModel.LoadAsync(_comicId, cts.Token);
        }
        catch (OperationCanceledException)
        {
            // Expected when navigating away while loading.
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"ComicDetailsPage OnAppearing error: {ex.Message}");
        }
    }

    /// <inheritdoc />
    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        CancelAppearingCts();
        _viewModel.Unsubscribe();
    }

    /// <summary>
    /// Replaces and returns a fresh page-scoped <see cref="CancellationTokenSource"/>.
    /// </summary>
    /// <returns>The active <see cref="CancellationTokenSource"/>.</returns>
    private CancellationTokenSource ReplaceAppearingCts()
    {
        CancelAppearingCts();
        _appearingCts = new CancellationTokenSource();
        return _appearingCts;
    }

    /// <summary>
    /// Cancels and disposes the active page-scoped <see cref="CancellationTokenSource"/>.
    /// </summary>
    private void CancelAppearingCts()
    {
        var previous = Interlocked.Exchange(ref _appearingCts, null);
        if (previous is not null)
        {
            previous.Cancel();
            previous.Dispose();
        }
    }
}
