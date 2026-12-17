using MComic.Services.Settings;

namespace MComic;

/// <summary>
/// Represents the root .NET MAUI application class for MComic.
/// </summary>
public partial class App : Microsoft.Maui.Controls.Application
{
    /// <summary>
    /// The injected root Shell instance.
    /// </summary>
    private readonly AppShell _appShell;

    /// <summary>
    /// The injected application settings service.
    /// </summary>
    private readonly IAppSettingsService _settingsService;

    /// <summary>
    /// Initializes a new instance of the <see cref="App"/> class and applies persisted theme and language settings.
    /// </summary>
    /// <param name="appShell">The injected <see cref="AppShell"/> instance.</param>
    /// <param name="settingsService">The injected <see cref="IAppSettingsService"/> instance.</param>
    public App(AppShell appShell, IAppSettingsService settingsService)
    {
        InitializeComponent();
        _appShell = appShell ?? throw new ArgumentNullException(nameof(appShell));
        _settingsService = settingsService ?? throw new ArgumentNullException(nameof(settingsService));
        _settingsService.Initialize();
    }

    /// <inheritdoc />
    protected override Window CreateWindow(IActivationState? activationState)
    {
        return new Window(_appShell);
    }
}
