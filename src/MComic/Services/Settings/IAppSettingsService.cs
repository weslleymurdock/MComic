using MComic.Domain.Enums;
using MComic.Models;
using MComic.Reader.Models;

namespace MComic.Services.Settings;

/// <summary>
/// Manages loading, persisting, and applying user presentation preferences.
/// </summary>
public interface IAppSettingsService
{
    /// <summary>
    /// Occurs whenever persisted user preferences change.
    /// </summary>
    event EventHandler<UserPreferences>? PreferencesChanged;

    /// <summary>
    /// Gets the currently active user preferences.
    /// </summary>
    UserPreferences Current { get; }

    /// <summary>
    /// Loads persisted preferences from storage and applies theme and language settings.
    /// </summary>
    void Initialize();

    /// <summary>
    /// Updates and persists the application theme preference.
    /// </summary>
    /// <param name="theme">The new theme preference.</param>
    void SetTheme(AppThemePreference theme);

    /// <summary>
    /// Updates and persists the UI language code (<c>pt-BR</c> or <c>en-US</c>).
    /// </summary>
    /// <param name="languageCode">The new language code.</param>
    void SetLanguage(string languageCode);

    /// <summary>
    /// Updates and persists the default reader mode.
    /// </summary>
    /// <param name="readingMode">The new default reading mode.</param>
    void SetDefaultReadingMode(ReadingMode readingMode);

    /// <summary>
    /// Updates and persists the default reading direction.
    /// </summary>
    /// <param name="readingDirection">The new default reading direction.</param>
    void SetDefaultReadingDirection(ReadingDirection readingDirection);

    /// <summary>
    /// Updates and persists the default page fit mode.
    /// </summary>
    /// <param name="fitMode">The new default fit mode.</param>
    void SetDefaultFitMode(ReaderFitMode fitMode);

    /// <summary>
    /// Updates and persists whether tapping a reader page toggles control visibility.
    /// </summary>
    /// <param name="hideControlsOnTap">Whether tap toggles reader controls.</param>
    void SetHideControlsOnTap(bool hideControlsOnTap);
}
