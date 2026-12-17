using System.ComponentModel;
using System.Globalization;

namespace MComic.Services.Localization;

/// <summary>
/// Provides localized user-facing strings and manages the active UI culture (<c>pt-BR</c> default, <c>en-US</c> secondary).
/// </summary>
public interface ILocalizationService : INotifyPropertyChanged
{
    /// <summary>
    /// Occurs when the active application culture changes.
    /// </summary>
    event EventHandler<CultureInfo>? CultureChanged;

    /// <summary>
    /// Gets the currently active UI <see cref="CultureInfo"/>.
    /// </summary>
    CultureInfo CurrentCulture { get; }

    /// <summary>
    /// Gets the localized string for the specified resource key.
    /// </summary>
    /// <param name="key">The resource key defined in <c>AppStrings.resx</c>.</param>
    /// <returns>The localized string, or the key itself as a predictable fallback if missing.</returns>
    string this[string key] { get; }

    /// <summary>
    /// Retrieves the localized string for the specified resource key.
    /// </summary>
    /// <param name="key">The resource key.</param>
    /// <returns>The localized string, or the key itself if missing.</returns>
    string GetString(string key);

    /// <summary>
    /// Formats a localized composite string using the active culture.
    /// </summary>
    /// <param name="key">The resource key containing format placeholders.</param>
    /// <param name="arguments">The format arguments.</param>
    /// <returns>The formatted localized string.</returns>
    string Format(string key, params object?[] arguments);

    /// <summary>
    /// Applies the specified UI language code (<c>pt-BR</c> or <c>en-US</c>), falling back to <c>pt-BR</c> for unsupported values.
    /// </summary>
    /// <param name="languageCode">The target culture code.</param>
    void SetLanguage(string languageCode);
}
