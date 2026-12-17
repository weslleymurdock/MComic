using MComic.Application.Abstractions.Persistence;
using MComic.Application.Abstractions.Providers;
using MComic.Application.Abstractions.Storage;
using MComic.Application.DependencyInjection;
using MComic.Application.Services;
using MComic.Infrastructure.DependencyInjection;
using MComic.Infrastructure.Persistence.Sqlite;
using MComic.Infrastructure.Providers.GoogleDrive;
using MComic.Infrastructure.Providers.GoogleDrive.Classification;
using MComic.Infrastructure.Providers.GoogleDrive.Client;
using MComic.Infrastructure.Providers.GoogleDrive.Mapping;
using MComic.Infrastructure.Providers.GoogleDrive.Resilience;
using MComic.Infrastructure.Storage;
using MComic.Infrastructure.Tests.TestHelpers;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace MComic.Infrastructure.Tests.DependencyInjection;

/// <summary>
/// Verifies dependency injection composition for <see cref="InfrastructureServiceCollectionExtensions"/>.
/// </summary>
public sealed class InfrastructureServiceCollectionExtensionsTests
{
    /// <summary>
    /// Verifies that all Google Drive Infrastructure services and Application provider registry entries resolve cleanly.
    /// </summary>
    [Fact]
    public void AddMComicInfrastructure_RegistersGoogleDriveProviderAndSupportingServices()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMComicApplication();
        services.AddMComicInfrastructure(options => options.ApiKey = "unit-test-key");

        using var provider = services.BuildServiceProvider(validateScopes: true);

        var registry = provider.GetRequiredService<IComicProviderRegistry>();
        var comicProvider = registry.GetProvider(GoogleDriveProviderConstants.ProviderId);
        var storageProvider = registry.GetStorageProvider(GoogleDriveProviderConstants.ProviderId);

        Assert.IsType<GoogleDriveComicProvider>(comicProvider);
        Assert.IsType<GoogleDriveStorageProvider>(storageProvider);
        Assert.NotNull(provider.GetRequiredService<IGoogleDriveUrlParser>());
        Assert.NotNull(provider.GetRequiredService<IGoogleDriveContentClassifier>());
        Assert.NotNull(provider.GetRequiredService<IGoogleDriveModelMapper>());
        Assert.NotNull(provider.GetRequiredService<IGoogleDriveDelayProvider>());
        Assert.NotNull(provider.GetRequiredService<IGoogleDriveJitterProvider>());
        Assert.NotNull(provider.GetRequiredService<IGoogleDriveRetryPolicy>());
        Assert.NotNull(provider.GetRequiredService<IGoogleDriveApiClient>());
    }

    /// <summary>
    /// Verifies that calling <see cref="InfrastructureServiceCollectionExtensions.AddMComicGoogleDriveProvider"/> multiple times
    /// does not register duplicate provider entries in <see cref="IComicProviderRegistry"/>.
    /// </summary>
    [Fact]
    public void AddMComicGoogleDriveProvider_CalledTwice_DoesNotDuplicateProviderRegistration()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMComicApplication();
        services.AddMComicGoogleDriveProvider();
        services.AddMComicGoogleDriveProvider();

        using var provider = services.BuildServiceProvider(validateScopes: true);
        var registry = provider.GetRequiredService<IComicProviderRegistry>();

        Assert.Single(registry.GetProviders());
        Assert.Equal(GoogleDriveProviderConstants.ProviderId, registry.GetProviders()[0].ProviderId);
    }

    /// <summary>
    /// Verifies that the complete Application and Infrastructure dependency graph resolves cleanly
    /// with scope validation enabled and respects custom platform-provided <see cref="IApplicationStoragePaths"/>.
    /// </summary>
    [Fact]
    public void AddMComicApplicationAndInfrastructure_ResolvesCompleteDependencyGraph()
    {
        using var scope = new TempStorageTestScope();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IApplicationStoragePaths>(scope);
        services.AddMComicApplication();
        services.AddMComicInfrastructure(options => options.ApiKey = "unit-test-key");

        using var provider = services.BuildServiceProvider(validateScopes: true);

        Assert.Same(scope, provider.GetRequiredService<IApplicationStoragePaths>());
        Assert.NotNull(provider.GetRequiredService<IStorageDirectoryResolver>());
        Assert.NotNull(provider.GetRequiredService<IActiveStorageResourceTracker>());
        Assert.NotNull(provider.GetRequiredService<ISqliteConnectionFactory>());
        Assert.NotNull(provider.GetRequiredService<ISqliteDatabaseInitializer>());
        Assert.IsType<SqliteComicLibraryRepository>(provider.GetRequiredService<IComicLibraryRepository>());
        Assert.IsType<SqliteReadingProgressRepository>(provider.GetRequiredService<IReadingProgressRepository>());
        Assert.IsType<LocalComicStorage>(provider.GetRequiredService<ILocalComicStorage>());
        Assert.IsType<FileSystemCacheManagementService>(provider.GetRequiredService<ICacheManagementService>());

        // Verify all Application services resolve cleanly against real Infrastructure implementations.
        Assert.NotNull(provider.GetRequiredService<IComicDiscoveryService>());
        Assert.NotNull(provider.GetRequiredService<IComicCatalogService>());
        Assert.NotNull(provider.GetRequiredService<IFavoriteService>());
        Assert.NotNull(provider.GetRequiredService<IReadingProgressService>());
        Assert.NotNull(provider.GetRequiredService<ILocalLibraryService>());
        Assert.NotNull(provider.GetRequiredService<IComicDownloadService>());
        Assert.NotNull(provider.GetRequiredService<IDownloadExecutionCoordinator>());
    }
}
