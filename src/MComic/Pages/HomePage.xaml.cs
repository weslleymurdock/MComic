using MComic.ViewModels;
using UraniumUI.Pages;

namespace MComic.Pages;

/// <summary>
/// Displays the Home screen shelves backed by <see cref="HomeViewModel"/>.
/// </summary>
public partial class HomePage : UraniumContentPage
{
    /// <summary>
    /// The injected presentation ViewModel.
    /// </summary>
    private readonly HomeViewModel _viewModel;

    /// <summary>
    /// Cancellation token source scoping asynchronous page loads to the active appearing lifecycle.
    /// </summary>
    private CancellationTokenSource? _appearingCts;

    /// <summary>
    /// Initializes a new instance of the <see cref="HomePage"/> class.
    /// </summary>
    /// <param name="viewModel">The injected <see cref="HomeViewModel"/>.</param>
    public HomePage(HomeViewModel viewModel)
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
            System.Diagnostics.Debug.WriteLine($"HomePage OnAppearing error: {ex.Message}");
        }
    }

    /// <inheritdoc />
    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        CancelAppearingCts();
        _viewModel.CancelBackgroundWork();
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
