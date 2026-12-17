namespace MComic.Services.Settings;

/// <summary>
/// Abstracts key-value preference persistence so settings services remain platform-independent and unit-testable.
/// </summary>
public interface IPreferencesStore
{
    /// <summary>
    /// Retrieves a stored string preference or returns <paramref name="defaultValue"/> when absent.
    /// </summary>
    /// <param name="key">The preference key.</param>
    /// <param name="defaultValue">The fallback value when the key does not exist.</param>
    /// <returns>The stored string value or <paramref name="defaultValue"/>.</returns>
    string GetString(string key, string defaultValue);

    /// <summary>
    /// Persists a string preference value.
    /// </summary>
    /// <param name="key">The preference key.</param>
    /// <param name="value">The value to store.</param>
    void SetString(string key, string value);

    /// <summary>
    /// Retrieves a stored boolean preference or returns <paramref name="defaultValue"/> when absent.
    /// </summary>
    /// <param name="key">The preference key.</param>
    /// <param name="defaultValue">The fallback value when the key does not exist.</param>
    /// <returns>The stored boolean value or <paramref name="defaultValue"/>.</returns>
    bool GetBool(string key, bool defaultValue);

    /// <summary>
    /// Persists a boolean preference value.
    /// </summary>
    /// <param name="key">The preference key.</param>
    /// <param name="value">The value to store.</param>
    void SetBool(string key, bool value);
}
