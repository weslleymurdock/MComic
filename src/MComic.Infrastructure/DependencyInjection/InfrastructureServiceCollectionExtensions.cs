using MComic.Application.Abstractions.Persistence;
using MComic.Application.Abstractions.Providers;
using MComic.Application.Abstractions.Storage;
using MComic.Infrastructure.Persistence.Sqlite;
using MComic.Infrastructure.Persistence.Sqlite.Migrations;
using MComic.Infrastructure.Providers.GoogleDrive;
using MComic.Infrastructure.Providers.GoogleDrive.Classification;
using MComic.Infrastructure.Providers.GoogleDrive.Client;
using MComic.Infrastructure.Providers.GoogleDrive.Mapping;
using MComic.Infrastructure.Providers.GoogleDrive.Resilience;
using MComic.Infrastructure.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace MComic.Infrastructure.DependencyInjection;

/// <summary>
/// Provides dependency injection registration extensions for the MComic Infrastructure layer.
/// </summary>
public static class InfrastructureServiceCollectionExtensions
{
    /// <summary>
    /// Registers all MComic Infrastructure services, including local SQLite persistence,
    /// offline comic storage, cache management, and the Google Drive public content provider.
    /// </summary>
    /// <param name="services">The target service collection.</param>
    /// <param name="configureGoogleDrive">An optional delegate to configure <see cref="GoogleDriveProviderOptions"/>.</param>
    /// <returns>The same <see cref="IServiceCollection"/> instance for fluent chaining.</returns>
    public static IServiceCollection AddMComicInfrastructure(
        this IServiceCollection services,
        Action<GoogleDriveProviderOptions>? configureGoogleDrive = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddMComicLocalPersistence();
        services.AddMComicGoogleDriveProvider(configureGoogleDrive);
        return services;
    }

    /// <summary>
    /// Registers local SQLite persistence, schema migrations, repositories, local comic content storage,
    /// active resource tracking, and cache management services.
    /// </summary>
    /// <param name="services">The target service collection.</param>
    /// <param name="configureSqlite">An optional delegate to configure <see cref="SqlitePersistenceOptions"/>.</param>
    /// <param name="configureStorage">An optional delegate to configure <see cref="LocalStorageOptions"/>.</param>
    /// <returns>The same <see cref="IServiceCollection"/> instance for fluent chaining.</returns>
    /// <remarks>
    /// <see cref="ISqliteConnectionFactory"/> creates a fresh <see cref="Microsoft.Data.Sqlite.SqliteConnection"/>
    /// per operation rather than sharing a single connection instance across threads. Repositories are registered as
    /// transient to align with transient Application services in MAUI, while the database initializer, storage path
    /// resolver, active resource tracker, local comic storage, and cache manager are registered as singletons so
    /// initialization synchronization and active-file tracking are shared across the process.
    /// <see cref="IApplicationStoragePaths"/> uses <c>TryAddSingleton</c> so platform hosts (such as .NET MAUI) or
    /// tests can register a platform-specific implementation before or after calling this method.
    /// </remarks>
    public static IServiceCollection AddMComicLocalPersistence(
        this IServiceCollection services,
        Action<SqlitePersistenceOptions>? configureSqlite = null,
        Action<LocalStorageOptions>? configureStorage = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddOptions<SqlitePersistenceOptions>();
        if (configureSqlite is not null)
        {
            services.Configure(configureSqlite);
        }

        services.AddOptions<LocalStorageOptions>();
        if (configureStorage is not null)
        {
            services.Configure(configureStorage);
        }

        services.TryAddSingleton<IApplicationStoragePaths, DefaultApplicationStoragePaths>();
        services.TryAddSingleton<IStorageDirectoryResolver, StorageDirectoryResolver>();
        services.TryAddSingleton<IActiveStorageResourceTracker, ActiveStorageResourceTracker>();
        services.TryAddSingleton<IStorageResourceLeaseTracker>(
            serviceProvider => serviceProvider.GetRequiredService<IActiveStorageResourceTracker>());

        services.TryAddSingleton<ISqliteConnectionFactory, SqliteConnectionFactory>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<ISqliteSchemaMigration, InitialSchemaMigration>());
        services.TryAddSingleton<ISqliteDatabaseInitializer, SqliteDatabaseInitializer>();

        services.TryAddTransient<IComicLibraryRepository, SqliteComicLibraryRepository>();
        services.TryAddTransient<IReadingProgressRepository, SqliteReadingProgressRepository>();

        services.TryAddSingleton<ILocalComicStorage, LocalComicStorage>();
        services.TryAddSingleton<ICacheManagementService, FileSystemCacheManagementService>();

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
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IComicProviderMetadataProvider, GoogleDriveProviderMetadataProvider>());

        return services;
    }
}
