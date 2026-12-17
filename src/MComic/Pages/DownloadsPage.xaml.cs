using MComic.ViewModels;
using UraniumUI.Pages;

namespace MComic.Pages;

/// <summary>
/// Displays active, failed, and completed offline downloads backed by <see cref="DownloadsViewModel"/>.
/// </summary>
public partial class DownloadsPage : UraniumContentPage
{
    /// <summary>
    /// The injected presentation ViewModel.
    /// </summary>
    private readonly DownloadsViewModel _viewModel;

    /// <summary>
    /// Cancellation token source scoping asynchronous page loads to the active appearing lifecycle.
    /// </summary>
    private CancellationTokenSource? _appearingCts;

    /// <summary>
    /// Initializes a new instance of the <see cref="DownloadsPage"/> class.
    /// </summary>
    /// <param name="viewModel">The injected <see cref="DownloadsViewModel"/>.</param>
    public DownloadsPage(DownloadsViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        BindingContext = viewModel;
    }

    /// <inheritdoc />
    protected override async void OnAppearing()
    {
        base.OnAppearing();
        var cts = ReplaceAppearingCts();
        try
        {
            await _viewModel.LoadAsync(cts.Token);
        }
        catch (OperationCanceledException)
        {
            // Expected when navigating away while loading.
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"DownloadsPage OnAppearing error: {ex.Message}");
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
