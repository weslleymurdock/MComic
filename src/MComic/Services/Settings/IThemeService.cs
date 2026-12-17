using MComic.Models;

namespace MComic.Services.Settings;

/// <summary>
/// Applies the user's selected theme preference to the running application UI.
/// </summary>
public interface IThemeService
{
    /// <summary>
    /// Applies the specified <see cref="AppThemePreference"/> to the application.
    /// </summary>
    /// <param name="theme">The theme preference to apply.</param>
    void ApplyTheme(AppThemePreference theme);
}
