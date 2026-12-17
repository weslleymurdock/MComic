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

        try
        {
            await _viewModel.LoadAsync(_comicId);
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
        _viewModel.Dispose();
    }
}
