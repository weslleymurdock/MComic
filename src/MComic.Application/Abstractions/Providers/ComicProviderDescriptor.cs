namespace MComic.Application.Abstractions.Providers;

/// <summary>
/// Describes a registered content provider, its capabilities, configuration state, and user-controlled availability.
/// </summary>
/// <param name="ProviderId">The unique, case-insensitive provider identifier.</param>
/// <param name="DisplayName">The human-readable display name of the provider.</param>
/// <param name="Capabilities">The bitmask of capabilities supported by this provider.</param>
/// <param name="IsConfigured">Indicates whether required external configuration is present without exposing secrets.</param>
/// <param name="IsEnabled">Indicates whether the provider is currently enabled by the user.</param>
/// <param name="DefaultPublicLink">An optional non-sensitive default public link configured for the provider.</param>
public sealed record ComicProviderDescriptor(
    string ProviderId,
    string DisplayName,
    ComicProviderCapabilities Capabilities,
    bool IsConfigured,
    bool IsEnabled,
    string? DefaultPublicLink = null)
{
    /// <summary>
    /// Gets a value indicating whether the provider is both enabled and properly configured for remote operations.
    /// </summary>
    public bool IsAvailable => IsEnabled && IsConfigured;

    /// <summary>
    /// Gets a value indicating whether the provider requires an API key that has not yet been configured.
    /// </summary>
    public bool RequiresConfigurationNotice =>
        Capabilities.HasFlag(ComicProviderCapabilities.RequiresApiKey) && !IsConfigured;
}
