using MComic.Services.Navigation;
using MComic.ViewModels;
using UraniumUI.Pages;

namespace MComic.Pages;

/// <summary>
/// Displays the comic reader viewport and overlay controls backed by <see cref="ReaderViewModel"/>.
/// </summary>
public partial class ReaderPage : UraniumContentPage, IQueryAttributable
{
    /// <summary>
    /// The injected reader ViewModel owning the active <see cref="MComic.Reader.Sessions.IComicReaderSession"/>.
    /// </summary>
    private readonly ReaderViewModel _viewModel;

    /// <summary>
    /// The comic identifier received via trim-safe Shell query navigation.
    /// </summary>
    private string? _comicId;

    /// <summary>
    /// Cancellation token source scoping asynchronous session opening to the active appearing lifecycle.
    /// </summary>
    private CancellationTokenSource? _appearingCts;

    /// <summary>
    /// Initializes a new instance of the <see cref="ReaderPage"/> class.
    /// </summary>
    /// <param name="viewModel">The injected <see cref="ReaderViewModel"/>.</param>
    public ReaderPage(ReaderViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        BindingContext = viewModel;
    }

    /// <summary>
    /// Flushes active reading progress safely when the application is suspended or backgrounded.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task representing the progress flush operation.</returns>
    public Task SaveProgressOnSuspendAsync(CancellationToken cancellationToken = default)
    {
        return _viewModel.SaveProgressOnSuspendAsync(cancellationToken);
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
            await _viewModel.OpenComicAsync(_comicId, cts.Token);
        }
        catch (OperationCanceledException)
        {
            // Expected when leaving the reader while opening a remote comic.
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"ReaderPage OnAppearing error: {ex.Message}");
        }
    }

    /// <inheritdoc />
    protected override async void OnDisappearing()
    {
        base.OnDisappearing();
        CancelAppearingCts();
        try
        {
            await _viewModel.CloseSessionAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"ReaderPage OnDisappearing error: {ex.Message}");
        }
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

    /// <summary>
    /// Handles vertical CollectionView scroll notifications to update the bounded page loading window.
    /// </summary>
    /// <param name="sender">The CollectionView instance.</param>
    /// <param name="e">The scroll event arguments.</param>
    private async void OnVerticalCollectionScrolled(object? sender, ItemsViewScrolledEventArgs e)
    {
        if (!_viewModel.IsVerticalMode)
        {
            return;
        }

        try
        {
            await _viewModel.OnVerticalPageVisibleAsync(e.CenterItemIndex);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"ReaderPage scroll error: {ex.Message}");
        }
    }
}
