using System.ComponentModel;
using System.Globalization;
using System.Resources;
using MComic.Models;

namespace MComic.Services.Localization;

/// <summary>
/// Manages application localization backed by <c>AppStrings.resx</c> (<c>pt-BR</c>) and <c>AppStrings.en-US.resx</c> (<c>en-US</c>).
/// </summary>
public sealed class LocalizationService : ILocalizationService
{
    /// <summary>
    /// The underlying resource manager for <c>AppStrings</c>.
    /// </summary>
    private readonly ResourceManager _resourceManager;

    /// <summary>
    /// The currently active application culture.
    /// </summary>
    private CultureInfo _currentCulture;

    /// <summary>
    /// Initializes a new instance of the <see cref="LocalizationService"/> class with <c>pt-BR</c> as the initial default culture.
    /// </summary>
    public LocalizationService()
        : this(new ResourceManager("MComic.Resources.Localization.AppStrings", typeof(LocalizationService).Assembly))
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="LocalizationService"/> class with a custom <see cref="ResourceManager"/>.
    /// </summary>
    /// <param name="resourceManager">The resource manager supplying localized strings.</param>
    public LocalizationService(ResourceManager resourceManager)
    {
        _resourceManager = resourceManager ?? throw new ArgumentNullException(nameof(resourceManager));
        _currentCulture = CultureInfo.GetCultureInfo(UserPreferences.DefaultLanguageCode);
        ApplyThreadCultures(_currentCulture);
    }

    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <inheritdoc />
    public event EventHandler<CultureInfo>? CultureChanged;

    /// <inheritdoc />
    public CultureInfo CurrentCulture => _currentCulture;

    /// <inheritdoc />
    public string this[string key] => GetString(key);

    /// <inheritdoc />
    public string GetString(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return string.Empty;
        }

        try
        {
            var value = _resourceManager.GetString(key, _currentCulture);
            if (!string.IsNullOrEmpty(value))
            {
                return value;
            }

            var fallback = _resourceManager.GetString(key, CultureInfo.GetCultureInfo(UserPreferences.DefaultLanguageCode));
            return string.IsNullOrEmpty(fallback) ? key : fallback;
        }
        catch (MissingManifestResourceException)
        {
            return key;
        }
    }

    /// <inheritdoc />
    public string Format(string key, params object?[] arguments)
    {
        var template = GetString(key);
        return string.Format(_currentCulture, template, arguments);
    }

    /// <inheritdoc />
    public void SetLanguage(string languageCode)
    {
        var normalized = NormalizeLanguageCode(languageCode);
        var nextCulture = CultureInfo.GetCultureInfo(normalized);

        if (string.Equals(_currentCulture.Name, nextCulture.Name, StringComparison.OrdinalIgnoreCase))
        {
            ApplyThreadCultures(nextCulture);
            return;
        }

        _currentCulture = nextCulture;
        ApplyThreadCultures(nextCulture);

        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CurrentCulture)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
        CultureChanged?.Invoke(this, nextCulture);
    }

    /// <summary>
    /// Normalizes a requested language code to one of the supported application cultures (<c>pt-BR</c> or <c>en-US</c>).
    /// </summary>
    /// <param name="languageCode">The requested language code.</param>
    /// <returns>The normalized supported culture code.</returns>
    public static string NormalizeLanguageCode(string? languageCode)
    {
        if (string.Equals(languageCode, UserPreferences.SecondaryLanguageCode, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(languageCode, "en", StringComparison.OrdinalIgnoreCase))
        {
            return UserPreferences.SecondaryLanguageCode;
        }

        return UserPreferences.DefaultLanguageCode;
    }

    /// <summary>
    /// Applies the specified culture to current and default thread culture settings.
    /// </summary>
    /// <param name="culture">The culture to apply.</param>
    private static void ApplyThreadCultures(CultureInfo culture)
    {
        CultureInfo.CurrentCulture = culture;
        CultureInfo.CurrentUICulture = culture;
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
    }
}
