using MComic.Services.Settings;

namespace MComic.Services.Platform;

/// <summary>
/// Implements <see cref="IPreferencesStore"/> backed by .NET MAUI <see cref="Preferences.Default"/>.
/// </summary>
public sealed class MauiPreferencesStore : IPreferencesStore
{
    /// <inheritdoc />
    public string GetString(string key, string defaultValue)
    {
        return Preferences.Default.Get(key, defaultValue);
    }

    /// <inheritdoc />
    public void SetString(string key, string value)
    {
        Preferences.Default.Set(key, value);
    }

    /// <inheritdoc />
    public bool GetBool(string key, bool defaultValue)
    {
        return Preferences.Default.Get(key, defaultValue);
    }

    /// <inheritdoc />
    public void SetBool(string key, bool value)
    {
        Preferences.Default.Set(key, value);
    }
}
