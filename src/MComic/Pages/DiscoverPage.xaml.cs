using MComic.ViewModels;
using UraniumUI.Pages;

namespace MComic.Pages;

/// <summary>
/// Displays public comic collection discovery backed by <see cref="DiscoverViewModel"/>.
/// </summary>
public partial class DiscoverPage : UraniumContentPage
{
    /// <summary>
    /// The injected presentation ViewModel.
    /// </summary>
    private readonly DiscoverViewModel _viewModel;

    /// <summary>
    /// Initializes a new instance of the <see cref="DiscoverPage"/> class.
    /// </summary>
    /// <param name="viewModel">The injected <see cref="DiscoverViewModel"/>.</param>
    public DiscoverPage(DiscoverViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        BindingContext = viewModel;
    }

    /// <inheritdoc />
    protected override void OnAppearing()
    {
        base.OnAppearing();
        _viewModel.RefreshProviders();
    }

    /// <inheritdoc />
    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _viewModel.CancelBackgroundWork();
    }
}
