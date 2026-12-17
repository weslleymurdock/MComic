using MComic.Application.Abstractions.Reader;
using MComic.Application.Abstractions.Storage;
using MComic.Reader.Caching;
using MComic.Reader.Imaging;
using MComic.Reader.Models;
using MComic.Reader.Ordering;
using MComic.Reader.Services;
using MComic.Reader.Sessions;
using MComic.Reader.Sources;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace MComic.Reader.DependencyInjection;

/// <summary>
/// Provides dependency injection registration extensions for the MComic Reader engine.
/// </summary>
public static class ReaderServiceCollectionExtensions
{
    /// <summary>
    /// Registers all MComic Reader engine services in the specified <see cref="IServiceCollection"/>.
    /// </summary>
    /// <param name="services">The target service collection.</param>
    /// <param name="configure">An optional delegate to configure <see cref="ReaderOptions"/>.</param>
    /// <returns>The same <see cref="IServiceCollection"/> instance for fluent chaining.</returns>
    /// <remarks>
    /// Stateless ordering, image inspection, page cache, and content-source factory services are registered as singletons
    /// with no per-session mutable state. <see cref="IComicReaderService"/> and <see cref="IReaderContentProvider"/> are
    /// registered as transient to align with transient Application services and Infrastructure repositories in .NET MAUI.
    /// Each opened <see cref="IComicReaderSession"/> is owned and disposed explicitly by its caller.
    /// </remarks>
    public static IServiceCollection AddMComicReader(
        this IServiceCollection services,
        Action<ReaderOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddOptions<ReaderOptions>();
        if (configure is not null)
        {
            services.Configure(configure);
        }

        services.TryAddSingleton<IStorageResourceLeaseTracker, FallbackStorageResourceLeaseTracker>();
        services.TryAddSingleton<INaturalPageOrderComparer, NaturalPageOrderComparer>();
        services.TryAddSingleton<IImageMetadataInspector, ImageMetadataInspector>();
        services.TryAddSingleton<IReaderPageCache, ReaderPageCache>();
        services.TryAddSingleton<IComicFormatDetector, ComicFormatDetector>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IComicFormatAdapter, CbzComicFormatAdapter>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IComicFormatAdapter, CbrComicFormatAdapter>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IComicFormatAdapter, PdfComicFormatAdapter>());
        services.TryAddSingleton<IComicContentSourceFactory, ComicContentSourceFactory>();

        services.TryAddTransient<IComicReaderService, ComicReaderService>();
        services.TryAddTransient<IReaderContentProvider, ReaderContentProvider>();

        return services;
    }
}
