using MComic.Application.Abstractions.Providers;
using MComic.Application.Exceptions;
using MComic.Application.Services;
using NSubstitute;
using Xunit;

namespace MComic.Application.Tests.Services;

/// <summary>
/// Verifies provider lookup, case-insensitivity, and validation rules of <see cref="ComicProviderRegistry"/>.
/// </summary>
public sealed class ComicProviderRegistryTests
{
    /// <summary>
    /// Verifies that registered discovery and storage providers are resolved case-insensitively.
    /// </summary>
    [Fact]
    public void Registry_ResolvesRegisteredProvidersCaseInsensitively()
    {
        var provider = Substitute.For<IComicProvider>();
        provider.ProviderId.Returns("google-drive");

        var storageProvider = Substitute.For<IComicStorageProvider>();
        storageProvider.ProviderId.Returns("google-drive");

        var registry = new ComicProviderRegistry([provider], [storageProvider]);

        Assert.Single(registry.GetProviders());
        Assert.Same(provider, registry.GetProvider("GOOGLE-DRIVE"));
        Assert.Same(storageProvider, registry.GetStorageProvider("  google-drive "));
        Assert.False(registry.TryGetProvider("unknown", out _));
        Assert.False(registry.TryGetStorageProvider("", out _));
    }

    /// <summary>
    /// Verifies that missing providers throw <see cref="ProviderNotFoundException"/> and duplicate IDs throw <see cref="ValidationException"/>.
    /// </summary>
    [Fact]
    public void Registry_ThrowsOnMissingOrDuplicateProviders()
    {
        var registry = new ComicProviderRegistry([], []);

        Assert.Throws<ProviderNotFoundException>(() => registry.GetProvider("dropbox"));
        Assert.Throws<ProviderNotFoundException>(() => registry.GetStorageProvider("dropbox"));

        var p1 = Substitute.For<IComicProvider>();
        p1.ProviderId.Returns("provider-a");
        var p2 = Substitute.For<IComicProvider>();
        p2.ProviderId.Returns("PROVIDER-A");

        Assert.Throws<ValidationException>(() => new ComicProviderRegistry([p1, p2], []));

        var blankProvider = Substitute.For<IComicProvider>();
        blankProvider.ProviderId.Returns("  ");
        Assert.Throws<ValidationException>(() => new ComicProviderRegistry([blankProvider], []));
    }
}
