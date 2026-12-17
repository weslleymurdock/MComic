using MComic.Domain.Enums;
using MComic.Reader.Models;

namespace MComic.Models;

/// <summary>
/// Represents persisted user preferences for appearance, localization, and default reader behavior.
/// </summary>
/// <param name="Theme">The preferred application theme.</param>
/// <param name="LanguageCode">The preferred UI culture code (<c>pt-BR</c> or <c>en-US</c>).</param>
/// <param name="DefaultReadingMode">The default reader layout mode.</param>
/// <param name="DefaultReadingDirection">The default reader progression direction.</param>
/// <param name="DefaultFitMode">The default page viewport fit mode.</param>
/// <param name="HideControlsOnTap">Whether tapping a comic page toggles reader controls visibility.</param>
public sealed record UserPreferences(
    AppThemePreference Theme,
    string LanguageCode,
    ReadingMode DefaultReadingMode,
    ReadingDirection DefaultReadingDirection,
    ReaderFitMode DefaultFitMode,
    bool HideControlsOnTap)
{
    /// <summary>
    /// The primary and default UI language code (Brazilian Portuguese).
    /// </summary>
    public const string DefaultLanguageCode = "pt-BR";

    /// <summary>
    /// The secondary UI language code (United States English).
    /// </summary>
    public const string SecondaryLanguageCode = "en-US";

    /// <summary>
    /// Gets the default user preferences applied on first launch.
    /// </summary>
    public static UserPreferences Default { get; } = new(
        Theme: AppThemePreference.System,
        LanguageCode: DefaultLanguageCode,
        DefaultReadingMode: ReadingMode.SinglePage,
        DefaultReadingDirection: ReadingDirection.LeftToRight,
        DefaultFitMode: ReaderFitMode.FitWidth,
        HideControlsOnTap: true);
}
