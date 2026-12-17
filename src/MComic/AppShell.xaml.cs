using System.Globalization;
using MComic.Pages;
using MComic.Services.Localization;
using MComic.Services.Navigation;

namespace MComic;

/// <summary>
/// Defines the primary Shell navigation hierarchy and localized tab titles for MComic.
/// </summary>
public partial class AppShell : Shell
{
    /// <summary>
    /// Tracks whether detail routes have already been registered with Shell routing.
    /// </summary>
    private static int _routesRegistered;

    /// <summary>
    /// The injected localization service providing localized tab titles.
    /// </summary>
    private readonly ILocalizationService _localization;

    /// <summary>
    /// Initializes a new instance of the <see cref="AppShell"/> class.
    /// </summary>
    /// <param name="localization">The injected <see cref="ILocalizationService"/>.</param>
    public AppShell(ILocalizationService localization)
    {
        InitializeComponent();
        _localization = localization ?? throw new ArgumentNullException(nameof(localization));

        RegisterDetailRoutes();
        ApplyLocalizedTitles();
        _localization.CultureChanged += OnCultureChanged;
    }

    /// <summary>
    /// Registers non-tab detail routes once at application startup.
    /// </summary>
    private static void RegisterDetailRoutes()
    {
        if (Interlocked.Exchange(ref _routesRegistered, 1) == 0)
        {
            Routing.RegisterRoute(AppRoutes.ComicDetails, typeof(ComicDetailsPage));
            Routing.RegisterRoute(AppRoutes.Reader, typeof(ReaderPage));
        }
    }

    /// <summary>
    /// Updates Shell tab titles whenever the active UI culture changes.
    /// </summary>
    /// <param name="sender">The localization service.</param>
    /// <param name="culture">The newly applied culture.</param>
    private void OnCultureChanged(object? sender, CultureInfo culture)
    {
        MainThread.BeginInvokeOnMainThread(ApplyLocalizedTitles);
    }

    /// <summary>
    /// Applies localized titles to all primary Shell navigation destinations.
    /// </summary>
    private void ApplyLocalizedTitles()
    {
        Title = _localization.GetString("Common_AppName");
        HomeTab.Title = _localization.GetString("Nav_Home");
        LibraryTab.Title = _localization.GetString("Nav_Library");
        DiscoverTab.Title = _localization.GetString("Nav_Discover");
        DownloadsTab.Title = _localization.GetString("Nav_Downloads");
        SettingsTab.Title = _localization.GetString("Nav_Settings");
    }
}
