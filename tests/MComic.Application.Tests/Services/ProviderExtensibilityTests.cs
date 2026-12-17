using MComic.Application.Abstractions.Providers;
using MComic.Application.Contracts;
using MComic.Application.Exceptions;
using MComic.Application.Services;
using MComic.Domain.Entities;
using MComic.Domain.ValueObjects;
using NSubstitute;
using Xunit;

namespace MComic.Application.Tests.Services;

/// <summary>
/// Validates Stage 7 provider registration, identifier validation, capability descriptors,
/// enable/disable state, and multi-provider failure isolation.
/// </summary>
public sealed class ProviderExtensibilityTests
{
    /// <summary>
    /// Verifies that malformed provider identifiers containing path or whitespace characters are rejected.
    /// </summary>
    /// <param name="invalidProviderId">The invalid provider identifier to test.</param>
    [Theory]
    [InlineData("../escape")]
    [InlineData("bad id")]
    [InlineData("-leading-hyphen")]
    [InlineData("provider/slash")]
    public void Registry_RejectsMalformedProviderIdentifiers(string invalidProviderId)
    {
        var provider = Substitute.For<IComicProvider>();
        provider.ProviderId.Returns(invalidProviderId);

        Assert.Throws<ValidationException>(() => new ComicProviderRegistry([provider], []));
    }

    /// <summary>
    /// Verifies that <see cref="ComicProviderStateService"/> exposes deterministic descriptors,
    /// validates public links, and isolates enable/disable state per provider.
    /// </summary>
    [Fact]
    public void ProviderStateService_ManagesDescriptorsAndPublicLinkValidation()
    {
        var providerA = CreateMockProvider("alpha-cloud", "Alpha Cloud");
        var providerB = CreateMockProvider("beta-cloud", "Beta Cloud");
        var storageA = CreateMockStorageProvider("alpha-cloud");

        var metadataA = Substitute.For<IComicProviderMetadataProvider>();
        metadataA.ProviderId.Returns("alpha-cloud");
        metadataA.DisplayName.Returns("Alpha Cloud");
        metadataA.Capabilities.Returns(
            ComicProviderCapabilities.PublicFolderDiscovery |
            ComicProviderCapabilities.ConfigurablePublicLink |
            ComicProviderCapabilities.RequiresApiKey);
        metadataA.GetConfigurationStatus().Returns(new ComicProviderConfigurationStatus(IsConfigured: true));
        metadataA.ValidatePublicLink(Arg.Any<string>())
            .Returns(call => call.Arg<string>().StartsWith("https://alpha.example/", StringComparison.OrdinalIgnoreCase));

        var registry = new ComicProviderRegistry([providerB, providerA], [storageA], [metadataA]);
        var stateService = new ComicProviderStateService(registry);

        var descriptors = stateService.GetProviderDescriptors();
        Assert.Equal(2, descriptors.Count);
        Assert.Equal("alpha-cloud", descriptors[0].ProviderId);
        Assert.Equal("beta-cloud", descriptors[1].ProviderId);
        Assert.True(descriptors[0].IsAvailable);
        Assert.True(descriptors[1].IsAvailable);

        // Invalid public link is rejected.
        Assert.Throws<ValidationException>(() =>
            stateService.SetConfiguredPublicLink("alpha-cloud", "https://evil.example/folder"));

        // Valid public link is saved and isolated to alpha-cloud.
        stateService.SetConfiguredPublicLink("alpha-cloud", "https://alpha.example/comics");
        Assert.Equal("https://alpha.example/comics", stateService.GetConfiguredPublicLink("alpha-cloud"));
        Assert.Null(stateService.GetConfiguredPublicLink("beta-cloud"));

        // Disabling alpha-cloud does not disable beta-cloud.
        stateService.SetProviderEnabled("alpha-cloud", false);
        Assert.False(stateService.IsProviderEnabled("alpha-cloud"));
        Assert.False(stateService.GetProviderDescriptor("alpha-cloud").IsAvailable);
        Assert.True(stateService.IsProviderEnabled("beta-cloud"));
    }

    /// <summary>
    /// Verifies that targeting a disabled provider fails with <see cref="ProviderAccessException"/>,
    /// while aggregate discovery skips disabled providers and isolates unrelated provider failures.
    /// </summary>
    [Fact]
    public async Task DiscoveryService_EnforcesDisabledStateAndIsolatesProviderFailures()
    {
        var ct = TestContext.Current.CancellationToken;

        var healthyProvider = CreateMockProvider("healthy-provider", "Healthy Provider");
        var healthyCollection = new ComicCollection(
            CollectionId.Create("healthy-col-1"),
            "Healthy Collection",
            sourceReference: new ProviderContentReference("healthy-provider", "folder-1"));
        healthyProvider.DiscoverCollectionsAsync(Arg.Any<ProviderContentReference?>(), ct)
            .Returns(Task.FromResult<IReadOnlyList<ComicCollection>>([healthyCollection]));

        var failingProvider = CreateMockProvider("failing-provider", "Failing Provider");
        failingProvider.DiscoverCollectionsAsync(Arg.Any<ProviderContentReference?>(), ct)
            .Returns<IReadOnlyList<ComicCollection>>(_ =>
                throw new ProviderAccessException("failing-provider", "Simulated remote outage."));

        var disabledProvider = CreateMockProvider("disabled-provider", "Disabled Provider");

        var registry = new ComicProviderRegistry(
            [healthyProvider, failingProvider, disabledProvider],
            []);
        var stateService = new ComicProviderStateService(registry);
        stateService.SetProviderEnabled("disabled-provider", false);

        var discoveryService = new ComicDiscoveryService(
            registry,
            libraryRepository: null,
            dateTimeProvider: null,
            providerStateService: stateService);

        // Targeting disabled provider directly throws ProviderAccessException.
        await Assert.ThrowsAsync<ProviderAccessException>(() =>
            discoveryService.DiscoverCollectionsAsync(
                new GetCollectionsRequest("disabled-provider", "root-1"),
                ct));

        // Aggregate discovery skips disabled provider and isolates failingProvider so healthyProvider succeeds.
        var response = await discoveryService.DiscoverCollectionsAsync(
            new GetCollectionsRequest(null, null),
            ct);

        Assert.Single(response.Collections);
        Assert.Equal("Healthy Collection", response.Collections[0].Name);
        Assert.Equal("healthy-provider", response.Collections[0].ProviderId);
        await disabledProvider.DidNotReceive()
            .DiscoverCollectionsAsync(Arg.Any<ProviderContentReference?>(), Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// Creates a mock <see cref="IComicProvider"/> with the specified identifier and display name.
    /// </summary>
    /// <param name="providerId">The provider identifier.</param>
    /// <param name="displayName">The display name.</param>
    /// <returns>A configured substitute.</returns>
    private static IComicProvider CreateMockProvider(string providerId, string displayName)
    {
        var provider = Substitute.For<IComicProvider>();
        provider.ProviderId.Returns(providerId);
        provider.DisplayName.Returns(displayName);
        return provider;
    }

    /// <summary>
    /// Creates a mock <see cref="IComicStorageProvider"/> with the specified identifier.
    /// </summary>
    /// <param name="providerId">The provider identifier.</param>
    /// <returns>A configured substitute.</returns>
    private static IComicStorageProvider CreateMockStorageProvider(string providerId)
    {
        var storage = Substitute.For<IComicStorageProvider>();
        storage.ProviderId.Returns(providerId);
        return storage;
    }
}
