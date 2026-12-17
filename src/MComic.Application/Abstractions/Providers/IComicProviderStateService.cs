namespace MComic.Application.Abstractions.Providers;

/// <summary>
/// Manages provider descriptors, availability, enable/disable state, and validated non-sensitive public link settings
/// across all registered content providers.
/// </summary>
public interface IComicProviderStateService
{
    /// <summary>
    /// Returns descriptors for all registered content providers in deterministic order.
    /// </summary>
    /// <returns>A read-only list of <see cref="ComicProviderDescriptor"/> instances.</returns>
    IReadOnlyList<ComicProviderDescriptor> GetProviderDescriptors();

    /// <summary>
    /// Returns the descriptor for a specific registered provider.
    /// </summary>
    /// <param name="providerId">The unique provider identifier.</param>
    /// <returns>The matching <see cref="ComicProviderDescriptor"/>.</returns>
    ComicProviderDescriptor GetProviderDescriptor(string providerId);

    /// <summary>
    /// Determines whether the specified provider is currently enabled.
    /// </summary>
    /// <param name="providerId">The unique provider identifier.</param>
    /// <returns><see langword="true"/> if enabled; otherwise, <see langword="false"/>.</returns>
    bool IsProviderEnabled(string providerId);

    /// <summary>
    /// Enables or disables the specified provider without deleting any comics previously stored from that provider.
    /// </summary>
    /// <param name="providerId">The unique provider identifier.</param>
    /// <param name="isEnabled"><see langword="true"/> to enable the provider; <see langword="false"/> to disable it.</param>
    void SetProviderEnabled(string providerId, bool isEnabled);

    /// <summary>
    /// Retrieves the effective non-sensitive default public link for the specified provider, if any.
    /// </summary>
    /// <param name="providerId">The unique provider identifier.</param>
    /// <returns>The configured public link, or <see langword="null"/> if none is configured.</returns>
    string? GetConfiguredPublicLink(string providerId);

    /// <summary>
    /// Validates and persists a non-sensitive default public link for the specified provider, or clears it when empty.
    /// </summary>
    /// <param name="providerId">The unique provider identifier.</param>
    /// <param name="publicLink">The public link or identifier to validate and store, or <see langword="null"/>/whitespace to clear.</param>
    void SetConfiguredPublicLink(string providerId, string? publicLink);

    /// <summary>
    /// Validates whether a user-supplied public link or resource identifier is valid for the specified provider.
    /// </summary>
    /// <param name="providerId">The unique provider identifier.</param>
    /// <param name="input">The user-supplied public link or identifier.</param>
    /// <returns><see langword="true"/> if valid; otherwise, <see langword="false"/>.</returns>
    bool ValidatePublicLink(string providerId, string input);
}
