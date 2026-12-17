namespace MComic.Application.Abstractions.Providers;

/// <summary>
/// Persists non-sensitive per-provider user settings such as enabled state and optional default public links.
/// </summary>
/// <remarks>
/// This store must never persist API keys, OAuth tokens, or other secrets.
/// </remarks>
public interface IComicProviderPreferenceStore
{
    /// <summary>
    /// Retrieves the persisted enabled state for the specified provider, or <see langword="null"/> if never explicitly set.
    /// </summary>
    /// <param name="providerId">The unique provider identifier.</param>
    /// <returns>The persisted enabled flag, or <see langword="null"/> to use the default enabled state.</returns>
    bool? GetProviderEnabled(string providerId);

    /// <summary>
    /// Persists the enabled state for the specified provider.
    /// </summary>
    /// <param name="providerId">The unique provider identifier.</param>
    /// <param name="isEnabled"><see langword="true"/> to enable the provider; <see langword="false"/> to disable it.</param>
    void SetProviderEnabled(string providerId, bool isEnabled);

    /// <summary>
    /// Retrieves the persisted non-sensitive default public link for the specified provider, if configured.
    /// </summary>
    /// <param name="providerId">The unique provider identifier.</param>
    /// <returns>The configured public link, or <see langword="null"/> if not set.</returns>
    string? GetDefaultPublicLink(string providerId);

    /// <summary>
    /// Persists or clears the non-sensitive default public link for the specified provider.
    /// </summary>
    /// <param name="providerId">The unique provider identifier.</param>
    /// <param name="publicLink">The validated public link to save, or <see langword="null"/>/whitespace to clear.</param>
    void SetDefaultPublicLink(string providerId, string? publicLink);
}
