using MComic.Application.Abstractions.Providers;
using MComic.Services.Settings;

namespace MComic.Services.Providers;

/// <summary>
/// Persists non-sensitive provider settings (enabled state and optional default public links)
/// in <see cref="IPreferencesStore"/> without ever storing secrets or credentials.
/// </summary>
/// <param name="preferencesStore">The platform-independent key-value preferences store.</param>
public sealed class PreferencesComicProviderPreferenceStore(
    IPreferencesStore preferencesStore) : IComicProviderPreferenceStore
{
    /// <summary>
    /// Prefix applied to all provider preference keys.
    /// </summary>
    private const string KeyPrefix = "mcomic.provider.";

    /// <inheritdoc />
    public bool? GetProviderEnabled(string providerId)
    {
        if (string.IsNullOrWhiteSpace(providerId))
        {
            return null;
        }

        var raw = preferencesStore.GetString(BuildEnabledKey(providerId), string.Empty);
        if (bool.TryParse(raw, out var parsed))
        {
            return parsed;
        }

        return null;
    }

    /// <inheritdoc />
    public void SetProviderEnabled(string providerId, bool isEnabled)
    {
        if (string.IsNullOrWhiteSpace(providerId))
        {
            return;
        }

        preferencesStore.SetString(BuildEnabledKey(providerId), isEnabled ? bool.TrueString : bool.FalseString);
    }

    /// <inheritdoc />
    public string? GetDefaultPublicLink(string providerId)
    {
        if (string.IsNullOrWhiteSpace(providerId))
        {
            return null;
        }

        var raw = preferencesStore.GetString(BuildPublicLinkKey(providerId), string.Empty);
        return string.IsNullOrWhiteSpace(raw) ? null : raw.Trim();
    }

    /// <inheritdoc />
    public void SetDefaultPublicLink(string providerId, string? publicLink)
    {
        if (string.IsNullOrWhiteSpace(providerId))
        {
            return;
        }

        preferencesStore.SetString(
            BuildPublicLinkKey(providerId),
            string.IsNullOrWhiteSpace(publicLink) ? string.Empty : publicLink.Trim());
    }

    /// <summary>
    /// Builds the preference key storing a provider's enabled flag.
    /// </summary>
    /// <param name="providerId">The provider identifier.</param>
    /// <returns>The normalized preference key.</returns>
    private static string BuildEnabledKey(string providerId) =>
        $"{KeyPrefix}{providerId.Trim().ToLowerInvariant()}.enabled";

    /// <summary>
    /// Builds the preference key storing a provider's optional non-sensitive default public link.
    /// </summary>
    /// <param name="providerId">The provider identifier.</param>
    /// <returns>The normalized preference key.</returns>
    private static string BuildPublicLinkKey(string providerId) =>
        $"{KeyPrefix}{providerId.Trim().ToLowerInvariant()}.public_link";
}
