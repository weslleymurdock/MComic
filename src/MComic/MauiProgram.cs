using MComic.Application.Abstractions.Storage;
using MComic.Application.DependencyInjection;
using MComic.Infrastructure.DependencyInjection;
using MComic.Reader.DependencyInjection;
using MComic.Storage;
using Microsoft.Extensions.Logging;

namespace MComic;

/// <summary>
/// Configures and builds the .NET MAUI application host and dependency injection composition root.
/// </summary>
public static class MauiProgram
{
    /// <summary>
    /// Creates and configures the <see cref="MauiApp"/> instance with Application, Infrastructure,
    /// and platform-specific storage path registrations.
    /// </summary>
    /// <returns>The configured <see cref="MauiApp"/> instance.</returns>
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
            });

        builder.Services.AddSingleton<IApplicationStoragePaths, MauiApplicationStoragePaths>();
        builder.Services.AddMComicApplication();
        builder.Services.AddMComicInfrastructure();
        builder.Services.AddMComicReader();

#if DEBUG
        builder.Logging.AddDebug();
#endif

        return builder.Build();
    }
}
