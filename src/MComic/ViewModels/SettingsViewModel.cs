using System.Globalization;
using MComic.Application.Abstractions.Storage;
using MComic.Domain.Enums;
using MComic.Models;
using MComic.Mvvm;
using MComic.Reader.Models;
using MComic.Services.Interaction;
using MComic.Services.Localization;
using MComic.Services.Providers;
using MComic.Services.Settings;

namespace MComic.ViewModels;

/// <summary>
/// Presentation ViewModel for the Settings screen managing theme, language,
/// default reader preferences, temporary cache cleanup, and provider configuration status.
/// </summary>
/// <param name="settingsService">The persisted user preferences service.</param>
/// <param name="cacheManagementService">The application cache management service.</param>
/// <param name="providerConfigurationStatus">The provider configuration status service.</param>
/// <param name="dialogService">The confirmation dialog and screen-reader announcement service.</param>
/// <param name="localization">The localization service.</param>
/// <param name="uiDispatcher">The UI thread dispatcher.</param>
public sealed class SettingsViewModel(
    IAppSettingsService settingsService,
    ICacheManagementService cacheManagementService,
    IProviderConfigurationStatusService providerConfigurationStatus,
    IDialogService dialogService,
    ILocalizationService localization,
    IUiDispatcher uiDispatcher) : ViewModelBase(localization)
{
    /// <summary>
    /// Backing field for <see cref="CacheSizeBytes"/>.
    /// </summary>
    private long _cacheSizeBytes;

    /// <summary>
    /// Backing field for <see cref="StatusMessage"/>.
    /// </summary>
    private string? _statusMessage;

    /// <summary>
    /// Gets or sets the selected theme preference.
    /// </summary>
    public AppThemePreference SelectedTheme
    {
        get => settingsService.Current.Theme;
        set
        {
            if (settingsService.Current.Theme != value)
            {
                settingsService.SetTheme(value);
                OnPropertyChanged();
                OnPropertyChanged(nameof(SelectedThemeIndex));
            }
        }
    }

    /// <summary>
    /// Gets or sets the zero-based picker index for <see cref="SelectedTheme"/>.
    /// </summary>
    public int SelectedThemeIndex
    {
        get => (int)SelectedTheme;
        set
        {
            if (Enum.IsDefined(typeof(AppThemePreference), value))
            {
                SelectedTheme = (AppThemePreference)value;
            }
        }
    }

    /// <summary>
    /// Gets or sets the selected language code (<c>pt-BR</c> or <c>en-US</c>).
    /// </summary>
    public string SelectedLanguageCode
    {
        get => settingsService.Current.LanguageCode;
        set
        {
            var normalized = LocalizationService.NormalizeLanguageCode(value);
            if (!string.Equals(settingsService.Current.LanguageCode, normalized, StringComparison.OrdinalIgnoreCase))
            {
                settingsService.SetLanguage(normalized);
                OnPropertyChanged();
                OnPropertyChanged(nameof(SelectedLanguageIndex));
                OnPropertyChanged(nameof(FormattedCacheSize));
                OnPropertyChanged(nameof(GoogleDriveStatusMessage));
            }
        }
    }

    /// <summary>
    /// Gets or sets the zero-based language index (<c>0</c> = <c>pt-BR</c>, <c>1</c> = <c>en-US</c>).
    /// </summary>
    public int SelectedLanguageIndex
    {
        get => string.Equals(SelectedLanguageCode, UserPreferences.SecondaryLanguageCode, StringComparison.OrdinalIgnoreCase)
            ? 1
            : 0;
        set => SelectedLanguageCode = value == 1
            ? UserPreferences.SecondaryLanguageCode
            : UserPreferences.DefaultLanguageCode;
    }

    /// <summary>
    /// Gets or sets the default reading mode.
    /// </summary>
    public ReadingMode DefaultReadingMode
    {
        get => settingsService.Current.DefaultReadingMode;
        set
        {
            if (settingsService.Current.DefaultReadingMode != value)
            {
                settingsService.SetDefaultReadingMode(value);
                OnPropertyChanged();
                OnPropertyChanged(nameof(SelectedReadingModeIndex));
            }
        }
    }

    /// <summary>
    /// Gets or sets the zero-based index for <see cref="DefaultReadingMode"/>.
    /// </summary>
    public int SelectedReadingModeIndex
    {
        get => (int)DefaultReadingMode;
        set
        {
            if (Enum.IsDefined(typeof(ReadingMode), value))
            {
                DefaultReadingMode = (ReadingMode)value;
            }
        }
    }

    /// <summary>
    /// Gets or sets the default reading direction.
    /// </summary>
    public ReadingDirection DefaultReadingDirection
    {
        get => settingsService.Current.DefaultReadingDirection;
        set
        {
            if (settingsService.Current.DefaultReadingDirection != value)
            {
                settingsService.SetDefaultReadingDirection(value);
                OnPropertyChanged();
                OnPropertyChanged(nameof(SelectedReadingDirectionIndex));
            }
        }
    }

    /// <summary>
    /// Gets or sets the zero-based index for <see cref="DefaultReadingDirection"/> (<c>0</c> = LTR, <c>1</c> = RTL).
    /// </summary>
    public int SelectedReadingDirectionIndex
    {
        get => DefaultReadingDirection == ReadingDirection.RightToLeft ? 1 : 0;
        set => DefaultReadingDirection = value == 1
            ? ReadingDirection.RightToLeft
            : ReadingDirection.LeftToRight;
    }

    /// <summary>
    /// Gets or sets the default page fit mode.
    /// </summary>
    public ReaderFitMode DefaultFitMode
    {
        get => settingsService.Current.DefaultFitMode;
        set
        {
            if (settingsService.Current.DefaultFitMode != value)
            {
                settingsService.SetDefaultFitMode(value);
                OnPropertyChanged();
                OnPropertyChanged(nameof(SelectedFitModeIndex));
            }
        }
    }

    /// <summary>
    /// Gets or sets the zero-based index for <see cref="DefaultFitMode"/>.
    /// </summary>
    public int SelectedFitModeIndex
    {
        get => (int)DefaultFitMode;
        set
        {
            if (Enum.IsDefined(typeof(ReaderFitMode), value))
            {
                DefaultFitMode = (ReaderFitMode)value;
            }
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether tapping the reader page toggles control visibility.
    /// </summary>
    public bool HideControlsOnTap
    {
        get => settingsService.Current.HideControlsOnTap;
        set
        {
            if (settingsService.Current.HideControlsOnTap != value)
            {
                settingsService.SetHideControlsOnTap(value);
                OnPropertyChanged();
            }
        }
    }

    /// <summary>
    /// Gets the current disposable cache size in bytes.
    /// </summary>
    public long CacheSizeBytes
    {
        get => _cacheSizeBytes;
        private set
        {
            if (SetProperty(ref _cacheSizeBytes, value))
            {
                OnPropertyChanged(nameof(FormattedCacheSize));
            }
        }
    }

    /// <summary>
    /// Gets a culture-formatted human-readable representation of <see cref="CacheSizeBytes"/>.
    /// </summary>
    public string FormattedCacheSize => FormatByteSize(_cacheSizeBytes, Strings.CurrentCulture);

    /// <summary>
    /// Gets a value indicating whether the Google Drive API key is configured.
    /// </summary>
    public bool IsGoogleDriveConfigured => providerConfigurationStatus.IsGoogleDriveApiKeyConfigured;

    /// <summary>
    /// Gets the localized Google Drive provider configuration status message.
    /// </summary>
    public string GoogleDriveStatusMessage => IsGoogleDriveConfigured
        ? Strings.GetString("Settings_GoogleDriveConfigured")
        : Strings.GetString("Settings_GoogleDriveNotConfigured");

    /// <summary>
    /// Gets an optional localized status message shown after actions such as cache cleanup.
    /// </summary>
    public string? StatusMessage
    {
        get => _statusMessage;
        private set
        {
            if (SetProperty(ref _statusMessage, value))
            {
                OnPropertyChanged(nameof(HasStatusMessage));
            }
        }
    }

    /// <summary>
    /// Gets a value indicating whether <see cref="StatusMessage"/> is non-empty.
    /// </summary>
    public bool HasStatusMessage => !string.IsNullOrWhiteSpace(_statusMessage);

    /// <summary>
    /// Gets the command that refreshes storage and cache statistics.
    /// </summary>
    public AsyncRelayCommand LoadCommand => field ??= new AsyncRelayCommand(LoadAsync);

    /// <summary>
    /// Gets the command that confirms and clears disposable temporary cache files.
    /// </summary>
    public AsyncRelayCommand ClearCacheCommand => field ??= new AsyncRelayCommand(ClearCacheAsync);

    /// <summary>
    /// Gets the command that selects a theme preference from a string parameter.
    /// </summary>
    public RelayCommand<string> SelectThemeCommand =>
        field ??= new RelayCommand<string>(themeName =>
        {
            if (Enum.TryParse<AppThemePreference>(themeName, ignoreCase: true, out var theme))
            {
                SelectedTheme = theme;
            }
        });

    /// <summary>
    /// Gets the command that selects a UI language code.
    /// </summary>
    public RelayCommand<string> SelectLanguageCommand =>
        field ??= new RelayCommand<string>(code =>
        {
            if (!string.IsNullOrWhiteSpace(code))
            {
                SelectedLanguageCode = code;
            }
        });

    /// <summary>
    /// Loads current cache size information asynchronously.
    /// </summary>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A task representing the asynchronous load operation.</returns>
    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        IsBusy = true;
        ClearError();

        try
        {
            var sizeBytes = await cacheManagementService.GetCacheSizeBytesAsync(cancellationToken)
                .ConfigureAwait(false);

            uiDispatcher.Dispatch(() =>
            {
                CacheSizeBytes = sizeBytes;
                OnPropertyChanged(nameof(GoogleDriveStatusMessage));
            });
        }
        catch (OperationCanceledException)
        {
            // Ignore cancellation.
        }
        catch (Exception ex)
        {
            uiDispatcher.Dispatch(() => ErrorMessage = MapExceptionToMessage(ex));
        }
        finally
        {
            uiDispatcher.Dispatch(() => IsBusy = false);
        }
    }

    /// <summary>
    /// Prompts for confirmation and clears non-active disposable cache files without affecting offline comics.
    /// </summary>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A task representing the cleanup operation.</returns>
    public async Task ClearCacheAsync(CancellationToken cancellationToken = default)
    {
        var confirmed = await dialogService.ConfirmAsync(
            Strings.GetString("Settings_ClearCacheConfirmTitle"),
            Strings.GetString("Settings_ClearCacheConfirmMessage"),
            Strings.GetString("Common_Confirm"),
            Strings.GetString("Common_Cancel")).ConfigureAwait(false);

        if (!confirmed)
        {
            return;
        }

        IsBusy = true;
        ClearError();

        try
        {
            var result = await cacheManagementService.ClearCacheAsync(cancellationToken)
                .ConfigureAwait(false);
            var remainingSize = await cacheManagementService.GetCacheSizeBytesAsync(cancellationToken)
                .ConfigureAwait(false);

            uiDispatcher.Dispatch(() =>
            {
                CacheSizeBytes = remainingSize;
                StatusMessage = Strings.Format("Settings_CacheClearedMessage", result.FilesDeleted);
                dialogService.Announce(StatusMessage);
            });
        }
        catch (OperationCanceledException)
        {
            // Ignore cancellation.
        }
        catch (Exception ex)
        {
            uiDispatcher.Dispatch(() => ErrorMessage = MapExceptionToMessage(ex));
        }
        finally
        {
            uiDispatcher.Dispatch(() => IsBusy = false);
        }
    }

    /// <summary>
    /// Formats a byte count using culture-appropriate decimal separators and binary size units.
    /// </summary>
    /// <param name="bytes">The size in bytes.</param>
    /// <param name="culture">The active culture.</param>
    /// <returns>A human-readable size string.</returns>
    public static string FormatByteSize(long bytes, CultureInfo culture)
    {
        if (bytes < 1024)
        {
            return string.Format(culture, "{0} B", Math.Max(0, bytes));
        }

        double value = bytes / 1024.0;
        string[] units = ["KB", "MB", "GB", "TB"];
        var unitIndex = 0;

        while (value >= 1024.0 && unitIndex < units.Length - 1)
        {
            value /= 1024.0;
            unitIndex++;
        }

        return string.Format(culture, "{0:0.##} {1}", value, units[unitIndex]);
    }
}
