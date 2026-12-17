using MComic.Application.Abstractions.Common;
using MComic.Application.Abstractions.Providers;
using MComic.Application.Abstractions.Storage;
using MComic.Application.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace MComic.Application.DependencyInjection;

/// <summary>
/// Provides dependency injection registration extensions for the MComic Application layer.
/// </summary>
public static class ApplicationServiceCollectionExtensions
{
    /// <summary>
    /// Registers all MComic Application layer services in the specified <see cref="IServiceCollection"/>.
    /// </summary>
    /// <param name="services">The target service collection.</param>
    /// <returns>The same <see cref="IServiceCollection"/> instance for fluent chaining.</returns>
    /// <remarks>
    /// Stateless or process-wide coordination helpers (<see cref="IDateTimeProvider"/>, <see cref="IComicProviderRegistry"/>,
    /// and <see cref="IDownloadExecutionCoordinator"/>) are registered as singletons using <c>TryAddSingleton</c> so tests or
    /// hosts can supply overrides if needed. Application use-case services are registered as transient because MAUI client apps
    /// do not create per-request DI scopes and transient registration prevents captive-dependency issues when infrastructure
    /// repositories are scoped or transient.
    /// </remarks>
    public static IServiceCollection AddMComicApplication(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton<IDateTimeProvider, SystemDateTimeProvider>();
        services.TryAddSingleton<IComicProviderRegistry, ComicProviderRegistry>();
        services.TryAddSingleton<IComicProviderStateService, ComicProviderStateService>();
        services.TryAddSingleton<IDownloadExecutionCoordinator, DownloadExecutionCoordinator>();

        services.TryAddTransient<IComicDiscoveryService, ComicDiscoveryService>();
        services.TryAddTransient<IComicCatalogService, ComicCatalogService>();
        services.TryAddTransient<IFavoriteService, FavoriteService>();
        services.TryAddTransient<IReadingProgressService, ReadingProgressService>();
        services.TryAddTransient<ILocalLibraryService, LocalLibraryService>();
        services.TryAddTransient<IComicDownloadService, ComicDownloadService>();

        return services;
    }
}
