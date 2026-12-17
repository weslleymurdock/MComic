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
        try
        {
            await _viewModel.LoadAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"SettingsPage OnAppearing error: {ex.Message}");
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
