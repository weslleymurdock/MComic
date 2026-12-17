namespace MComic.Application.Abstractions.Providers;

/// <summary>
/// Exposes provider-specific capabilities, non-sensitive configuration status, and public link validation
/// without leaking provider implementation types into Application or Presentation.
/// </summary>
public interface IComicProviderMetadataProvider
{
    /// <summary>
    /// Gets the unique, case-insensitive identifier of the provider described by this metadata provider.
    /// </summary>
    string ProviderId { get; }

    /// <summary>
    /// Gets the human-readable display name of the provider.
    /// </summary>
    string DisplayName { get; }

    /// <summary>
    /// Gets the capabilities supported by this provider.
    /// </summary>
    ComicProviderCapabilities Capabilities { get; }

    /// <summary>
    /// Inspects the provider's current runtime configuration without exposing secrets.
    /// </summary>
    /// <returns>The non-sensitive configuration status for this provider.</returns>
    ComicProviderConfigurationStatus GetConfigurationStatus();

    /// <summary>
    /// Validates whether a user-supplied public link or resource identifier is syntactically valid for this provider.
    /// </summary>
    /// <param name="input">The user-supplied public URL or identifier.</param>
    /// <returns><see langword="true"/> if the input is valid for this provider; otherwise, <see langword="false"/>.</returns>
    bool ValidatePublicLink(string input);
}
