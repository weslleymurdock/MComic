using MComic.Application.Abstractions.Providers;
using MComic.Application.Contracts;
using MComic.Application.Exceptions;
using MComic.Application.Services;
using MComic.Domain.Entities;
using MComic.Domain.Enums;
using MComic.Domain.ValueObjects;
using NSubstitute;
using Xunit;

namespace MComic.Application.Tests.Services;

/// <summary>
/// Verifies discovery workflows, validation, and cancellation propagation in <see cref="ComicDiscoveryService"/>.
/// </summary>
public sealed class ComicDiscoveryServiceTests
{
    /// <summary>
    /// Fixed reference timestamp for deterministic tests.
    /// </summary>
    private static readonly DateTimeOffset BaseTime = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// Verifies that discovering collections without a provider ID queries all registered providers.
    /// </summary>
    [Fact]
    public async Task DiscoverCollectionsAsync_QueriesAllProvidersWhenProviderIdOmitted()
    {
        var p1 = Substitute.For<IComicProvider>();
        p1.ProviderId.Returns("provider-1");
        p1.DiscoverCollectionsAsync(null, Arg.Any<CancellationToken>())
            .Returns([new ComicCollection(CollectionId.Create("c1"), "Sci-Fi")]);

        var p2 = Substitute.For<IComicProvider>();
        p2.ProviderId.Returns("provider-2");
        p2.DiscoverCollectionsAsync(null, Arg.Any<CancellationToken>())
            .Returns([new ComicCollection(CollectionId.Create("c2"), "Fantasy")]);

        var registry = new ComicProviderRegistry([p1, p2], []);
        var service = new ComicDiscoveryService(registry);

        var response = await service.DiscoverCollectionsAsync(
            new GetCollectionsRequest(),
            TestContext.Current.CancellationToken);

        Assert.Equal(2, response.Collections.Count);
        Assert.Contains(response.Collections, c => c.Name == "Sci-Fi");
        Assert.Contains(response.Collections, c => c.Name == "Fantasy");
    }

    /// <summary>
    /// Verifies that specifying a root resource ID without a provider ID throws <see cref="ValidationException"/>.
    /// </summary>
    [Fact]
    public async Task DiscoverCollectionsAsync_WithRootResourceWithoutProvider_ThrowsValidationException()
    {
        var service = new ComicDiscoveryService(new ComicProviderRegistry([], []));

        await Assert.ThrowsAsync<ValidationException>(() =>
            service.DiscoverCollectionsAsync(
                new GetCollectionsRequest(ProviderId: null, RootResourceId: "folder-1"),
                TestContext.Current.CancellationToken));
    }

    /// <summary>
    /// Verifies that discovering comics maps domain entities to provider-independent summaries and propagates cancellation tokens.
    /// </summary>
    [Fact]
    public async Task DiscoverComicsAsync_ReturnsMappedSummaries_AndPropagatesCancellation()
    {
        var provider = Substitute.For<IComicProvider>();
        provider.ProviderId.Returns("test-provider");

        var comic = new ComicBook(
            ComicId.Create("comic-1"),
            "Akira #1",
            new ProviderContentReference("test-provider", "file-1"),
            new ComicFileInfo("akira-01.cbz", ComicFormat.Cbz, 1024),
            BaseTime,
            declaredPageCount: 30);

        using var cts = new CancellationTokenSource();
        provider.DiscoverComicsAsync(
                Arg.Is<ProviderContentReference>(r => r.ProviderId == "test-provider" && r.ResourceId == "folder-9"),
                cts.Token)
            .Returns([comic]);

        var service = new ComicDiscoveryService(new ComicProviderRegistry([provider], []));

        var response = await service.DiscoverComicsAsync(
            new DiscoverComicsRequest("test-provider", "folder-9"),
            cts.Token);

        Assert.Equal("test-provider", response.ProviderId);
        Assert.Equal("folder-9", response.CollectionResourceId);
        var summary = Assert.Single(response.Comics);
        Assert.Equal("Akira #1", summary.Title);
        Assert.Equal(ComicFormat.Cbz, summary.Format);

        await provider.Received(1).DiscoverComicsAsync(Arg.Any<ProviderContentReference>(), cts.Token);
    }

    /// <summary>
    /// Verifies that invalid discovery requests and cancelled tokens fail appropriately.
    /// </summary>
    [Fact]
    public async Task DiscoverComicsAsync_InvalidInputsOrCancellation_ThrowsExpectedException()
    {
        var service = new ComicDiscoveryService(new ComicProviderRegistry([], []));

        await Assert.ThrowsAsync<ValidationException>(() =>
            service.DiscoverComicsAsync(new DiscoverComicsRequest("", "folder-1"), TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<ValidationException>(() =>
            service.DiscoverComicsAsync(new DiscoverComicsRequest("provider", " "), TestContext.Current.CancellationToken));

        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            service.DiscoverComicsAsync(new DiscoverComicsRequest("provider", "folder-1"), cts.Token));
    }
}
