using MComic.Domain.Enums;
using MComic.Models;
using MComic.Reader.Models;
using MComic.Services.Localization;

namespace MComic.Services.Settings;

/// <summary>
/// Persists user preferences through <see cref="IPreferencesStore"/> and coordinates theme and culture application.
/// </summary>
/// <param name="preferencesStore">The underlying preference storage abstraction.</param>
/// <param name="themeService">The service applying theme preferences to the UI.</param>
/// <param name="localizationService">The service applying UI culture changes.</param>
public sealed class AppSettingsService(
    IPreferencesStore preferencesStore,
    IThemeService themeService,
    ILocalizationService localizationService) : IAppSettingsService
{
    /// <summary>
    /// Storage key for the theme preference.
    /// </summary>
    private const string ThemeKey = "mcomic.settings.theme";

    /// <summary>
    /// Storage key for the language preference.
    /// </summary>
    private const string LanguageKey = "mcomic.settings.language";

    /// <summary>
    /// Storage key for the default reading mode preference.
    /// </summary>
    private const string ReadingModeKey = "mcomic.settings.reading_mode";

    /// <summary>
    /// Storage key for the default reading direction preference.
    /// </summary>
    private const string ReadingDirectionKey = "mcomic.settings.reading_direction";

    /// <summary>
    /// Storage key for the default page fit mode preference.
    /// </summary>
    private const string FitModeKey = "mcomic.settings.fit_mode";

    /// <summary>
    /// Storage key for the hide-controls-on-tap reader preference.
    /// </summary>
    private const string HideControlsOnTapKey = "mcomic.settings.hide_controls_on_tap";

    /// <summary>
    /// The cached active preferences snapshot.
    /// </summary>
    private UserPreferences _current = UserPreferences.Default;

    /// <inheritdoc />
    public event EventHandler<UserPreferences>? PreferencesChanged;

    /// <inheritdoc />
    public UserPreferences Current => _current;

    /// <inheritdoc />
    public void Initialize()
    {
        var theme = ParseEnum(
            preferencesStore.GetString(ThemeKey, UserPreferences.Default.Theme.ToString()),
            UserPreferences.Default.Theme);

        var language = LocalizationService.NormalizeLanguageCode(
            preferencesStore.GetString(LanguageKey, UserPreferences.DefaultLanguageCode));

        var readingMode = ParseEnum(
            preferencesStore.GetString(ReadingModeKey, UserPreferences.Default.DefaultReadingMode.ToString()),
            UserPreferences.Default.DefaultReadingMode);

        var readingDirection = ParseEnum(
            preferencesStore.GetString(ReadingDirectionKey, UserPreferences.Default.DefaultReadingDirection.ToString()),
            UserPreferences.Default.DefaultReadingDirection);

        var fitMode = ParseEnum(
            preferencesStore.GetString(FitModeKey, UserPreferences.Default.DefaultFitMode.ToString()),
            UserPreferences.Default.DefaultFitMode);

        var hideControlsOnTap = preferencesStore.GetBool(
            HideControlsOnTapKey,
            UserPreferences.Default.HideControlsOnTap);

        _current = new UserPreferences(
            theme,
            language,
            readingMode,
            readingDirection,
            fitMode,
            hideControlsOnTap);

        localizationService.SetLanguage(_current.LanguageCode);
        themeService.ApplyTheme(_current.Theme);
    }

    /// <inheritdoc />
    public void SetTheme(AppThemePreference theme)
    {
        if (_current.Theme == theme)
        {
            themeService.ApplyTheme(theme);
            return;
        }

        preferencesStore.SetString(ThemeKey, theme.ToString());
        _current = _current with { Theme = theme };
        themeService.ApplyTheme(theme);
        PreferencesChanged?.Invoke(this, _current);
    }

    /// <inheritdoc />
    public void SetLanguage(string languageCode)
    {
        var normalized = LocalizationService.NormalizeLanguageCode(languageCode);
        if (string.Equals(_current.LanguageCode, normalized, StringComparison.OrdinalIgnoreCase))
        {
            localizationService.SetLanguage(normalized);
            return;
        }

        preferencesStore.SetString(LanguageKey, normalized);
        _current = _current with { LanguageCode = normalized };
        localizationService.SetLanguage(normalized);
        PreferencesChanged?.Invoke(this, _current);
    }

    /// <inheritdoc />
    public void SetDefaultReadingMode(ReadingMode readingMode)
    {
        if (_current.DefaultReadingMode == readingMode)
        {
            return;
        }

        preferencesStore.SetString(ReadingModeKey, readingMode.ToString());
        _current = _current with { DefaultReadingMode = readingMode };
        PreferencesChanged?.Invoke(this, _current);
    }

    /// <inheritdoc />
    public void SetDefaultReadingDirection(ReadingDirection readingDirection)
    {
        if (_current.DefaultReadingDirection == readingDirection)
        {
            return;
        }

        preferencesStore.SetString(ReadingDirectionKey, readingDirection.ToString());
        _current = _current with { DefaultReadingDirection = readingDirection };
        PreferencesChanged?.Invoke(this, _current);
    }

    /// <inheritdoc />
    public void SetDefaultFitMode(ReaderFitMode fitMode)
    {
        if (_current.DefaultFitMode == fitMode)
        {
            return;
        }

        preferencesStore.SetString(FitModeKey, fitMode.ToString());
        _current = _current with { DefaultFitMode = fitMode };
        PreferencesChanged?.Invoke(this, _current);
    }

    /// <inheritdoc />
    public void SetHideControlsOnTap(bool hideControlsOnTap)
    {
        if (_current.HideControlsOnTap == hideControlsOnTap)
        {
            return;
        }

        preferencesStore.SetBool(HideControlsOnTapKey, hideControlsOnTap);
        _current = _current with { HideControlsOnTap = hideControlsOnTap };
        PreferencesChanged?.Invoke(this, _current);
    }

    /// <summary>
    /// Safely parses an enumeration string with a fallback value.
    /// </summary>
    /// <typeparam name="TEnum">The target enumeration type.</typeparam>
    /// <param name="rawValue">The persisted string representation.</param>
    /// <param name="fallback">The fallback value used when parsing fails.</param>
    /// <returns>The parsed enum value or <paramref name="fallback"/>.</returns>
    private static TEnum ParseEnum<TEnum>(string rawValue, TEnum fallback)
        where TEnum : struct, Enum
    {
        return Enum.TryParse<TEnum>(rawValue, ignoreCase: true, out var parsed)
            ? parsed
            : fallback;
    }
}
