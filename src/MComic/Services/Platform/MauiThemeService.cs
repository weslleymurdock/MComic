using MComic.Models;
using MComic.Services.Settings;

namespace MComic.Services.Platform;

/// <summary>
/// Implements <see cref="IThemeService"/> by applying <see cref="AppTheme"/> on the current MAUI application instance.
/// </summary>
public sealed class MauiThemeService : IThemeService
{
    /// <inheritdoc />
    public void ApplyTheme(AppThemePreference theme)
    {
        var application = Microsoft.Maui.Controls.Application.Current;
        if (application is null)
        {
            return;
        }

        application.UserAppTheme = theme switch
        {
            AppThemePreference.Light => AppTheme.Light,
            AppThemePreference.Dark => AppTheme.Dark,
            _ => AppTheme.Unspecified,
        };
    }
}
