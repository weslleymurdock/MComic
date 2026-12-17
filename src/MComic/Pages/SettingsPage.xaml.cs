using MComic.Domain.Enums;
using MComic.Models;
using MComic.Reader.Models;
using MComic.ViewModels;
using UraniumUI.Pages;

namespace MComic.Pages;

/// <summary>
/// Displays application settings backed by <see cref="SettingsViewModel"/>.
/// </summary>
public partial class SettingsPage : UraniumContentPage
{
    /// <summary>
    /// The injected presentation ViewModel.
    /// </summary>
    private readonly SettingsViewModel _viewModel;

    /// <summary>
    /// Cancellation token source scoping asynchronous settings loads to the active appearing lifecycle.
    /// </summary>
    private CancellationTokenSource? _appearingCts;

    /// <summary>
    /// Initializes a new instance of the <see cref="SettingsPage"/> class.
    /// </summary>
    /// <param name="viewModel">The injected <see cref="SettingsViewModel"/>.</param>
    public SettingsPage(SettingsViewModel viewModel)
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
            System.Diagnostics.Debug.WriteLine($"SettingsPage OnAppearing error: {ex.Message}");
        }
    }

    /// <inheritdoc />
    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        CancelAppearingCts();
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
    /// Forwards default reading mode button selection to <see cref="SettingsViewModel"/>.
    /// </summary>
    /// <param name="sender">The clicked button.</param>
    /// <param name="e">The click event arguments.</param>
    private void OnSelectReadingModeClicked(object? sender, EventArgs e)
    {
        if (sender is Button { CommandParameter: string raw } &&
            Enum.TryParse<ReadingMode>(raw, ignoreCase: true, out var mode))
        {
            _viewModel.DefaultReadingMode = mode;
        }
    }

    /// <summary>
    /// Forwards default reading direction button selection to <see cref="SettingsViewModel"/>.
    /// </summary>
    /// <param name="sender">The clicked button.</param>
    /// <param name="e">The click event arguments.</param>
    private void OnSelectReadingDirectionClicked(object? sender, EventArgs e)
    {
        if (sender is Button { CommandParameter: string raw } &&
            Enum.TryParse<ReadingDirection>(raw, ignoreCase: true, out var direction))
        {
            _viewModel.DefaultReadingDirection = direction;
        }
    }

    /// <summary>
    /// Forwards default page fit mode button selection to <see cref="SettingsViewModel"/>.
    /// </summary>
    /// <param name="sender">The clicked button.</param>
    /// <param name="e">The click event arguments.</param>
    private void OnSelectFitModeClicked(object? sender, EventArgs e)
    {
        if (sender is Button { CommandParameter: string raw } &&
            Enum.TryParse<ReaderFitMode>(raw, ignoreCase: true, out var fitMode))
        {
            _viewModel.DefaultFitMode = fitMode;
        }
    }
}
