using MComic.Application.Abstractions.Providers;
using MComic.Application.Abstractions.Storage;
using MComic.Application.DependencyInjection;
using MComic.Infrastructure.DependencyInjection;
using MComic.Pages;
using MComic.Reader.DependencyInjection;
using MComic.Services.Covers;
using MComic.Services.Downloads;
using MComic.Services.Interaction;
using MComic.Services.Localization;
using MComic.Services.Navigation;
using MComic.Services.Platform;
using MComic.Services.Providers;
using MComic.Services.Settings;
using MComic.Storage;
using MComic.ViewModels;
using Microsoft.Extensions.Logging;
using UraniumUI;

namespace MComic;

/// <summary>
/// Configures and builds the .NET MAUI application host and dependency injection composition root.
/// </summary>
public static class MauiProgram
{
    /// <summary>
    /// Environment variable name used to supply the Google Drive public API key without hardcoding secrets.
    /// </summary>
    public const string GoogleDriveApiKeyEnvironmentVariable = "MCOMIC_GOOGLE_DRIVE_API_KEY";

    /// <summary>
    /// Environment variable name used to supply an optional default public Google Drive root folder ID or URL.
    /// </summary>
    public const string GoogleDriveDefaultRootEnvironmentVariable = "MCOMIC_GOOGLE_DRIVE_DEFAULT_ROOT";

    /// <summary>
    /// Creates and configures the <see cref="MauiApp"/> instance with UraniumUI, Application,
    /// Infrastructure, Reader, and Presentation registrations.
    /// </summary>
    /// <returns>The configured <see cref="MauiApp"/> instance.</returns>
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .UseUraniumUI()
            .UseUraniumUIMaterial()
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
                fonts.AddMaterialSymbolsFonts();
            });

        RegisterApplicationLayers(builder.Services);
        RegisterPresentationLayer(builder.Services);

#if DEBUG
        builder.Logging.AddDebug();
#endif

        return builder.Build();
    }

    /// <summary>
    /// Registers core Application, Infrastructure, Reader, and platform storage services.
    /// </summary>
    /// <param name="services">The target service collection.</param>
    private static void RegisterApplicationLayers(IServiceCollection services)
    {
        services.AddSingleton<IApplicationStoragePaths, MauiApplicationStoragePaths>();
        services.AddSingleton<IPreferencesStore, MauiPreferencesStore>();
        services.AddSingleton<IComicProviderPreferenceStore, PreferencesComicProviderPreferenceStore>();
        services.AddMComicApplication();
        services.AddMComicInfrastructure(options =>
        {
            var apiKey = Environment.GetEnvironmentVariable(GoogleDriveApiKeyEnvironmentVariable);
            if (!string.IsNullOrWhiteSpace(apiKey))
            {
                options.ApiKey = apiKey;
            }

            var defaultRoot = Environment.GetEnvironmentVariable(GoogleDriveDefaultRootEnvironmentVariable);
            if (!string.IsNullOrWhiteSpace(defaultRoot))
            {
                options.DefaultRootFolderId = defaultRoot;
            }
        });
        services.AddMComicReader();
    }

    /// <summary>
    /// Registers presentation services, ViewModels, Pages, and Shell root navigation.
    /// </summary>
    /// <param name="services">The target service collection.</param>
    private static void RegisterPresentationLayer(IServiceCollection services)
    {
        // Singleton app-wide presentation services
        services.AddSingleton<ILocalizationService, LocalizationService>();
        services.AddSingleton<IThemeService, MauiThemeService>();
        services.AddSingleton<IAppSettingsService, AppSettingsService>();
        services.AddSingleton<INavigationService, ShellNavigationService>();
        services.AddSingleton<IDialogService, MauiDialogService>();
        services.AddSingleton<IUiDispatcher, MauiUiDispatcher>();
        services.AddSingleton<IDownloadTrackerService, DownloadTrackerService>();
        services.AddSingleton<IComicCoverService, ComicCoverService>();
        services.AddSingleton<IProviderConfigurationStatusService, ProviderConfigurationStatusService>();
        services.AddSingleton<AppShell>();

        // Transient ViewModels (per-page presentation state)
        services.AddTransient<HomeViewModel>();
        services.AddTransient<LibraryViewModel>();
        services.AddTransient<DiscoverViewModel>();
        services.AddTransient<ComicDetailsViewModel>();
        services.AddTransient<DownloadsViewModel>();
        services.AddTransient<SettingsViewModel>();
        services.AddTransient<ReaderViewModel>();

        // Transient Pages
        services.AddTransient<HomePage>();
        services.AddTransient<LibraryPage>();
        services.AddTransient<DiscoverPage>();
        services.AddTransient<ComicDetailsPage>();
        services.AddTransient<DownloadsPage>();
        services.AddTransient<SettingsPage>();
        services.AddTransient<ReaderPage>();
    }
}
