using MComic.Application.Abstractions.Common;
using MComic.Application.Abstractions.Persistence;
using MComic.Application.Abstractions.Providers;
using MComic.Application.Abstractions.Storage;
using MComic.Application.DependencyInjection;
using MComic.Application.Services;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace MComic.Application.Tests.DependencyInjection;

/// <summary>
/// Verifies that <see cref="ApplicationServiceCollectionExtensions.AddMComicApplication"/> registers all Application services cleanly.
/// </summary>
public sealed class ApplicationServiceCollectionExtensionsTests
{
    /// <summary>
    /// Verifies that every Application service interface resolves from the DI container once infrastructure abstractions are supplied.
    /// </summary>
    [Fact]
    public void AddMComicApplication_ResolvesAllApplicationServices()
    {
        var services = new ServiceCollection();

        services.AddSingleton(Substitute.For<IComicLibraryRepository>());
        services.AddSingleton(Substitute.For<IReadingProgressRepository>());
        services.AddSingleton(Substitute.For<ILocalComicStorage>());
        services.AddMComicApplication();

        using var provider = services.BuildServiceProvider(validateScopes: true);

        Assert.NotNull(provider.GetRequiredService<IDateTimeProvider>());
        Assert.NotNull(provider.GetRequiredService<IComicProviderRegistry>());
        Assert.NotNull(provider.GetRequiredService<IComicDiscoveryService>());
        Assert.NotNull(provider.GetRequiredService<IComicCatalogService>());
        Assert.NotNull(provider.GetRequiredService<IFavoriteService>());
        Assert.NotNull(provider.GetRequiredService<IReadingProgressService>());
        Assert.NotNull(provider.GetRequiredService<ILocalLibraryService>());
        Assert.NotNull(provider.GetRequiredService<IComicDownloadService>());
    }
}
