using MComic.Application.Abstractions.Storage;
using MComic.Pages;
using MComic.Services.Settings;
using Microsoft.Extensions.Logging;

namespace MComic;

/// <summary>
/// Represents the root .NET MAUI application class for MComic, coordinating startup preferences,
/// orphaned temporary file cleanup, and active reader progress flushing during application suspension.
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
    /// The injected cache management service used to clean up orphaned temporary files on startup.
    /// </summary>
    private readonly ICacheManagementService _cacheManagementService;

    /// <summary>
    /// The injected logger for application lifecycle diagnostics.
    /// </summary>
    private readonly ILogger<App> _logger;

    /// <summary>
    /// Tracks whether startup temporary-file cleanup has already been triggered.
    /// </summary>
    private int _startupCleanupStarted;

    /// <summary>
    /// Initializes a new instance of the <see cref="App"/> class and applies persisted theme and language settings.
    /// </summary>
    /// <param name="appShell">The injected <see cref="AppShell"/> instance.</param>
    /// <param name="settingsService">The injected <see cref="IAppSettingsService"/> instance.</param>
    /// <param name="cacheManagementService">The injected <see cref="ICacheManagementService"/> instance.</param>
    /// <param name="logger">The injected <see cref="ILogger{TCategoryName}"/> instance.</param>
    public App(
        AppShell appShell,
        IAppSettingsService settingsService,
        ICacheManagementService cacheManagementService,
        ILogger<App> logger)
    {
        InitializeComponent();
        _appShell = appShell ?? throw new ArgumentNullException(nameof(appShell));
        _settingsService = settingsService ?? throw new ArgumentNullException(nameof(settingsService));
        _cacheManagementService = cacheManagementService ?? throw new ArgumentNullException(nameof(cacheManagementService));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _settingsService.Initialize();
    }

    /// <inheritdoc />
    protected override Window CreateWindow(IActivationState? activationState)
    {
        var window = new Window(_appShell);
        window.Created += OnWindowCreated;
        window.Deactivated += OnWindowSuspending;
        window.Stopped += OnWindowSuspending;
        window.Destroying += OnWindowDestroying;
        return window;
    }

    /// <summary>
    /// Triggers non-blocking cleanup of abandoned temporary download files once when the main window is created.
    /// </summary>
    /// <param name="sender">The window raising the event.</param>
    /// <param name="e">The event arguments.</param>
    private async void OnWindowCreated(object? sender, EventArgs e)
    {
        if (Interlocked.Exchange(ref _startupCleanupStarted, 1) != 0)
        {
            return;
        }

        try
        {
            var result = await _cacheManagementService
                .CleanupOrphanedTemporaryFilesAsync(CancellationToken.None)
                .ConfigureAwait(false);

            if (result.FilesDeleted > 0)
            {
                _logger.LogInformation(
                    "Cleaned up {FileCount} orphaned temporary file(s) ({BytesFreed} bytes) on startup.",
                    result.FilesDeleted,
                    result.BytesFreed);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Startup orphaned temporary-file cleanup failed.");
        }
    }

    /// <summary>
    /// Flushes active reader progress when the application window is deactivated or stopped.
    /// </summary>
    /// <param name="sender">The window raising the event.</param>
    /// <param name="e">The event arguments.</param>
    private async void OnWindowSuspending(object? sender, EventArgs e)
    {
        try
        {
            if (Shell.Current?.CurrentPage is ReaderPage readerPage)
            {
                await readerPage.SaveProgressOnSuspendAsync().ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to flush reading progress during application suspension.");
        }
    }

    /// <summary>
    /// Detaches window lifecycle handlers when the window is destroying.
    /// </summary>
    /// <param name="sender">The window raising the event.</param>
    /// <param name="e">The event arguments.</param>
    private void OnWindowDestroying(object? sender, EventArgs e)
    {
        if (sender is Window window)
        {
            window.Created -= OnWindowCreated;
            window.Deactivated -= OnWindowSuspending;
            window.Stopped -= OnWindowSuspending;
            window.Destroying -= OnWindowDestroying;
        }
    }
}
