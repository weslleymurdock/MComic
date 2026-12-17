using MComic.Application.Abstractions.Providers;
using MComic.Infrastructure.Providers.GoogleDrive;
using MComic.Infrastructure.Providers.GoogleDrive.Classification;
using MComic.Infrastructure.Providers.GoogleDrive.Client;
using MComic.Infrastructure.Providers.GoogleDrive.Mapping;
using MComic.Infrastructure.Providers.GoogleDrive.Resilience;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace MComic.Infrastructure.DependencyInjection;

/// <summary>
/// Provides dependency injection registration extensions for the MComic Infrastructure layer.
/// </summary>
public static class InfrastructureServiceCollectionExtensions
{
    /// <summary>
    /// Registers all MComic Infrastructure services, including the Google Drive public content provider.
    /// </summary>
    /// <param name="services">The target service collection.</param>
    /// <param name="configureGoogleDrive">An optional delegate to configure <see cref="GoogleDriveProviderOptions"/>.</param>
    /// <returns>The same <see cref="IServiceCollection"/> instance for fluent chaining.</returns>
    public static IServiceCollection AddMComicInfrastructure(
        this IServiceCollection services,
        Action<GoogleDriveProviderOptions>? configureGoogleDrive = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddMComicGoogleDriveProvider(configureGoogleDrive);
        return services;
    }

    /// <summary>
    /// Registers the Google Drive public content provider and its supporting HTTP, parsing, classification,
    /// mapping, and resilience services in the specified <see cref="IServiceCollection"/>.
    /// </summary>
    /// <param name="services">The target service collection.</param>
    /// <param name="configure">An optional delegate to configure <see cref="GoogleDriveProviderOptions"/>.</param>
    /// <returns>The same <see cref="IServiceCollection"/> instance for fluent chaining.</returns>
    /// <remarks>
    /// All Google Drive services are stateless and obtain HTTP clients through <see cref="IHttpClientFactory"/>,
    /// so they are registered as singletons to align with the singleton <see cref="IComicProviderRegistry"/> without
    /// introducing captive dependencies. <c>TryAddEnumerable</c> is used for <see cref="IComicProvider"/> and
    /// <see cref="IComicStorageProvider"/> so additional storage providers can be registered alongside Google Drive.
    /// </remarks>
    public static IServiceCollection AddMComicGoogleDriveProvider(
        this IServiceCollection services,
        Action<GoogleDriveProviderOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddOptions<GoogleDriveProviderOptions>();
        if (configure is not null)
        {
            services.Configure(configure);
        }

        services.AddHttpClient(GoogleDriveProviderConstants.HttpClientName);

        services.TryAddSingleton<IGoogleDriveUrlParser, GoogleDriveUrlParser>();
        services.TryAddSingleton<IGoogleDriveContentClassifier, GoogleDriveContentClassifier>();
        services.TryAddSingleton<IGoogleDriveModelMapper, GoogleDriveModelMapper>();
        services.TryAddSingleton<IGoogleDriveDelayProvider, SystemGoogleDriveDelayProvider>();
        services.TryAddSingleton<IGoogleDriveJitterProvider, RandomGoogleDriveJitterProvider>();
        services.TryAddSingleton<IGoogleDriveRetryPolicy, GoogleDriveRetryPolicy>();
        services.TryAddSingleton<IGoogleDriveApiClient, GoogleDriveApiClient>();

        services.TryAddEnumerable(ServiceDescriptor.Singleton<IComicProvider, GoogleDriveComicProvider>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IComicStorageProvider, GoogleDriveStorageProvider>());

        return services;
    }
}
