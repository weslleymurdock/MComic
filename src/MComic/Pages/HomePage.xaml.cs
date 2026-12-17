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
        try
        {
            await _viewModel.LoadAsync();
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
        _viewModel.CancelBackgroundWork();
    }
}
