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
    /// Initializes a new instance of the <see cref="ReaderPage"/> class.
    /// </summary>
    /// <param name="viewModel">The injected <see cref="ReaderViewModel"/>.</param>
    public ReaderPage(ReaderViewModel viewModel)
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
            await _viewModel.OpenComicAsync(_comicId);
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
