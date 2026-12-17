using System.Collections.Concurrent;
using MComic.Application.Abstractions.Providers;
using MComic.Application.Exceptions;

namespace MComic.Application.Services;

/// <summary>
/// Manages provider descriptors, availability, enable/disable toggles, and non-sensitive default public links
/// for all registered content providers without exposing secrets.
/// </summary>
/// <param name="providerRegistry">The registry containing all registered providers and optional metadata providers.</param>
/// <param name="preferenceStore">Optional persistent store for non-sensitive provider preferences.</param>
public sealed class ComicProviderStateService(
    IComicProviderRegistry providerRegistry,
    IComicProviderPreferenceStore? preferenceStore = null) : IComicProviderStateService
{
    /// <summary>
    /// In-memory fallback map storing provider enabled flags when no persistent preference store is registered.
    /// </summary>
    private readonly ConcurrentDictionary<string, bool> _inMemoryEnabledStates = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// In-memory fallback map storing optional non-sensitive default public links when no persistent preference store is registered.
    /// </summary>
    private readonly ConcurrentDictionary<string, string?> _inMemoryPublicLinks = new(StringComparer.OrdinalIgnoreCase);

    /// <inheritdoc />
    public IReadOnlyList<ComicProviderDescriptor> GetProviderDescriptors()
    {
        return providerRegistry.GetProviders()
            .Select(BuildDescriptor)
            .ToList()
            .AsReadOnly();
    }

    /// <inheritdoc />
    public ComicProviderDescriptor GetProviderDescriptor(string providerId)
    {
        var provider = providerRegistry.GetProvider(providerId);
        return BuildDescriptor(provider);
    }

    /// <inheritdoc />
    public bool IsProviderEnabled(string providerId)
    {
        var provider = providerRegistry.GetProvider(providerId);
        return ResolveEnabledState(provider.ProviderId);
    }

    /// <inheritdoc />
    public void SetProviderEnabled(string providerId, bool isEnabled)
    {
        var provider = providerRegistry.GetProvider(providerId);
        if (preferenceStore is not null)
        {
            preferenceStore.SetProviderEnabled(provider.ProviderId, isEnabled);
        }
        else
        {
            _inMemoryEnabledStates[provider.ProviderId] = isEnabled;
        }
    }

    /// <inheritdoc />
    public string? GetConfiguredPublicLink(string providerId)
    {
        var provider = providerRegistry.GetProvider(providerId);
        return ResolveConfiguredPublicLink(provider.ProviderId);
    }

    /// <inheritdoc />
    public void SetConfiguredPublicLink(string providerId, string? publicLink)
    {
        var provider = providerRegistry.GetProvider(providerId);
        var trimmed = string.IsNullOrWhiteSpace(publicLink) ? null : publicLink.Trim();

        if (trimmed is not null && !ValidatePublicLink(provider.ProviderId, trimmed))
        {
            throw new ValidationException(
                $"The configured public link is not valid for provider '{provider.ProviderId}'.");
        }

        if (preferenceStore is not null)
        {
            preferenceStore.SetDefaultPublicLink(provider.ProviderId, trimmed);
        }
        else
        {
            _inMemoryPublicLinks[provider.ProviderId] = trimmed;
        }
    }

    /// <inheritdoc />
    public bool ValidatePublicLink(string providerId, string input)
    {
        var provider = providerRegistry.GetProvider(providerId);
        if (string.IsNullOrWhiteSpace(input))
        {
            return false;
        }

        var trimmed = input.Trim();
        if (providerRegistry.TryGetMetadataProvider(provider.ProviderId, out var metadataProvider) &&
            metadataProvider is not null)
        {
            return metadataProvider.ValidatePublicLink(trimmed);
        }

        return trimmed.Length <= 2048;
    }

    /// <summary>
    /// Constructs a <see cref="ComicProviderDescriptor"/> by combining provider registration,
    /// optional <see cref="IComicProviderMetadataProvider"/> status, and user-controlled state.
    /// </summary>
    /// <param name="provider">The registered content provider.</param>
    /// <returns>The constructed provider descriptor.</returns>
    private ComicProviderDescriptor BuildDescriptor(IComicProvider provider)
    {
        var isEnabled = ResolveEnabledState(provider.ProviderId);

        if (providerRegistry.TryGetMetadataProvider(provider.ProviderId, out var metadataProvider) &&
            metadataProvider is not null)
        {
            var status = metadataProvider.GetConfigurationStatus();
            var userPublicLink = ResolveUserPublicLink(provider.ProviderId);
            var effectivePublicLink = !string.IsNullOrWhiteSpace(userPublicLink)
                ? userPublicLink
                : status.DefaultPublicLink;

            return new ComicProviderDescriptor(
                ProviderId: provider.ProviderId,
                DisplayName: metadataProvider.DisplayName,
                Capabilities: metadataProvider.Capabilities,
                IsConfigured: status.IsConfigured,
                IsEnabled: isEnabled,
                DefaultPublicLink: effectivePublicLink);
        }

        var hasStorage = providerRegistry.TryGetStorageProvider(provider.ProviderId, out _);
        var defaultCapabilities =
            ComicProviderCapabilities.PublicFolderDiscovery |
            ComicProviderCapabilities.MetadataRetrieval |
            (hasStorage
                ? ComicProviderCapabilities.ContentStreaming | ComicProviderCapabilities.OfflineDownload
                : ComicProviderCapabilities.None);

        return new ComicProviderDescriptor(
            ProviderId: provider.ProviderId,
            DisplayName: provider.DisplayName,
            Capabilities: defaultCapabilities,
            IsConfigured: true,
            IsEnabled: isEnabled,
            DefaultPublicLink: ResolveUserPublicLink(provider.ProviderId));
    }

    /// <summary>
    /// Resolves whether the specified provider is currently enabled (defaulting to <see langword="true"/>).
    /// </summary>
    /// <param name="providerId">The normalized provider identifier.</param>
    /// <returns><see langword="true"/> if enabled; otherwise, <see langword="false"/>.</returns>
    private bool ResolveEnabledState(string providerId)
    {
        if (preferenceStore is not null)
        {
            return preferenceStore.GetProviderEnabled(providerId) ?? true;
        }

        return _inMemoryEnabledStates.GetValueOrDefault(providerId, true);
    }

    /// <summary>
    /// Resolves the user-configured public link from the preference store or in-memory map.
    /// </summary>
    /// <param name="providerId">The normalized provider identifier.</param>
    /// <returns>The user-configured public link, or <see langword="null"/>.</returns>
    private string? ResolveUserPublicLink(string providerId)
    {
        if (preferenceStore is not null)
        {
            return preferenceStore.GetDefaultPublicLink(providerId);
        }

        return _inMemoryPublicLinks.GetValueOrDefault(providerId);
    }

    /// <summary>
    /// Resolves the effective configured public link, preferring user settings over provider defaults.
    /// </summary>
    /// <param name="providerId">The normalized provider identifier.</param>
    /// <returns>The effective public link, or <see langword="null"/>.</returns>
    private string? ResolveConfiguredPublicLink(string providerId)
    {
        var userLink = ResolveUserPublicLink(providerId);
        if (!string.IsNullOrWhiteSpace(userLink))
        {
            return userLink;
        }

        if (providerRegistry.TryGetMetadataProvider(providerId, out var metadataProvider) &&
            metadataProvider is not null)
        {
            return metadataProvider.GetConfigurationStatus().DefaultPublicLink;
        }

        return null;
    }
}
