namespace MComic.Application.Abstractions.Providers;

/// <summary>
/// Represents the non-sensitive runtime configuration status of a content provider.
/// </summary>
/// <param name="IsConfigured">Indicates whether required external configuration (such as an API key) is present.</param>
/// <param name="DefaultPublicLink">An optional non-sensitive default public folder or resource link configured for the provider.</param>
public sealed record ComicProviderConfigurationStatus(
    bool IsConfigured,
    string? DefaultPublicLink = null);
