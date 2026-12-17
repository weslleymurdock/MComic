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
        try
        {
            await _viewModel.LoadAsync();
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
        _viewModel.Dispose();
    }
}
