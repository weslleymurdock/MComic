using System.Xml.Linq;
using MComic.Application.Abstractions.Storage;
using MComic.Application.Contracts;
using MComic.App.Tests.TestHelpers;
using MComic.Domain.Enums;
using MComic.Models;
using MComic.Reader.Models;
using MComic.Services.Interaction;
using MComic.Services.Localization;
using MComic.Services.Providers;
using MComic.Services.Settings;
using MComic.ViewModels;
using NSubstitute;
using Xunit;

namespace MComic.App.Tests;

/// <summary>
/// Unit tests validating resource key synchronization, localization defaults/switching,
/// settings persistence, and <see cref="SettingsViewModel"/> behavior.
/// </summary>
public sealed class LocalizationAndSettingsTests
{
    /// <summary>
    /// Verifies that <c>AppStrings.resx</c> (<c>pt-BR</c>) and <c>AppStrings.en-US.resx</c> (<c>en-US</c>)
    /// contain the exact same set of non-empty resource keys.
    /// </summary>
    [Fact]
    public void ResxFiles_PtBrAndEnUs_HaveSynchronizedNonEmptyKeys()
    {
        var repoRoot = FindRepositoryRoot();
        var ptBrPath = Path.Combine(repoRoot, "src", "MComic", "Resources", "Localization", "AppStrings.resx");
        var enUsPath = Path.Combine(repoRoot, "src", "MComic", "Resources", "Localization", "AppStrings.en-US.resx");

        var ptBrEntries = ReadResxEntries(ptBrPath);
        var enUsEntries = ReadResxEntries(enUsPath);

        Assert.NotEmpty(ptBrEntries);
        Assert.Equal(ptBrEntries.Keys.OrderBy(k => k), enUsEntries.Keys.OrderBy(k => k));
        Assert.All(ptBrEntries, kv => Assert.False(string.IsNullOrWhiteSpace(kv.Value), $"Empty pt-BR value for {kv.Key}"));
        Assert.All(enUsEntries, kv => Assert.False(string.IsNullOrWhiteSpace(kv.Value), $"Empty en-US value for {kv.Key}"));
    }

    /// <summary>
    /// Verifies that <see cref="LocalizationService"/> defaults to <c>pt-BR</c> and switches cleanly to <c>en-US</c>.
    /// </summary>
    [Fact]
    public void LocalizationService_DefaultsToPtBr_AndSwitchesToEnUs()
    {
        var localization = new LocalizationService();

        Assert.Equal("pt-BR", localization.CurrentCulture.Name);
        Assert.Equal("Início", localization.GetString("Nav_Home"));

        var changedCount = 0;
        localization.CultureChanged += (_, _) => changedCount++;

        localization.SetLanguage("en-US");

        Assert.Equal("en-US", localization.CurrentCulture.Name);
        Assert.Equal("Home", localization.GetString("Nav_Home"));
        Assert.Equal(1, changedCount);

        localization.SetLanguage("fr-FR");
        Assert.Equal("pt-BR", localization.CurrentCulture.Name);
    }

    /// <summary>
    /// Verifies that <see cref="AppSettingsService"/> persists and restores theme, language, and reader preferences.
    /// </summary>
    [Fact]
    public void AppSettingsService_PersistsAndRestoresAllPreferences()
    {
        var store = new InMemoryPreferencesStore();
        var themeService = Substitute.For<IThemeService>();
        var localization = new LocalizationService();

        var service = new AppSettingsService(store, themeService, localization);
        service.Initialize();
        service.SetTheme(AppThemePreference.Dark);
        service.SetLanguage("en-US");
        service.SetDefaultReadingMode(ReadingMode.Vertical);
        service.SetDefaultReadingDirection(ReadingDirection.RightToLeft);
        service.SetDefaultFitMode(ReaderFitMode.FitHeight);
        service.SetHideControlsOnTap(false);

        var reloadedLocalization = new LocalizationService();
        var reloadedTheme = Substitute.For<IThemeService>();
        var reloaded = new AppSettingsService(store, reloadedTheme, reloadedLocalization);
        reloaded.Initialize();

        Assert.Equal(AppThemePreference.Dark, reloaded.Current.Theme);
        Assert.Equal("en-US", reloaded.Current.LanguageCode);
        Assert.Equal(ReadingMode.Vertical, reloaded.Current.DefaultReadingMode);
        Assert.Equal(ReadingDirection.RightToLeft, reloaded.Current.DefaultReadingDirection);
        Assert.Equal(ReaderFitMode.FitHeight, reloaded.Current.DefaultFitMode);
        Assert.False(reloaded.Current.HideControlsOnTap);
        reloadedTheme.Received(1).ApplyTheme(AppThemePreference.Dark);
        Assert.Equal("en-US", reloadedLocalization.CurrentCulture.Name);
    }

    /// <summary>
    /// Verifies that <see cref="SettingsViewModel"/> loads cache usage, updates preferences, and clears cache only when confirmed.
    /// </summary>
    [Fact]
    public async Task SettingsViewModel_UpdatesPreferencesAndClearsCacheOnConfirmation()
    {
        var store = new InMemoryPreferencesStore();
        var themeService = Substitute.For<IThemeService>();
        var localization = new LocalizationService();
        var settings = new AppSettingsService(store, themeService, localization);
        settings.Initialize();

        var cacheService = Substitute.For<ICacheManagementService>();
        cacheService.GetCacheSizeBytesAsync(Arg.Any<CancellationToken>()).Returns(4096L, 0L);
        cacheService.ClearCacheAsync(Arg.Any<CancellationToken>())
            .Returns(new CacheCleanupResult(FilesDeleted: 3, BytesFreed: 4096L, SkippedActiveFiles: 0));

        var providerStatus = Substitute.For<IProviderConfigurationStatusService>();
        providerStatus.IsGoogleDriveApiKeyConfigured.Returns(true);

        var dialog = Substitute.For<IDialogService>();
        dialog.ConfirmAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>())
            .Returns(Task.FromResult(true));

        var vm = new SettingsViewModel(
            settings,
            cacheService,
            providerStatus,
            dialog,
            localization,
            new ImmediateUiDispatcher());

        var ct = TestContext.Current.CancellationToken;
        await vm.LoadAsync(ct);
        Assert.Equal(4096L, vm.CacheSizeBytes);

        vm.SelectedTheme = AppThemePreference.Light;
        vm.SelectedLanguageCode = "en-US";
        Assert.Equal(AppThemePreference.Light, settings.Current.Theme);
        Assert.Equal("en-US", settings.Current.LanguageCode);

        await vm.ClearCacheAsync(ct);
        Assert.Equal(0L, vm.CacheSizeBytes);
        Assert.True(vm.HasStatusMessage);
        await cacheService.Received(1).ClearCacheAsync(Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// Locates the repository root directory by walking upward until <c>MComic.slnx</c> is found.
    /// </summary>
    /// <returns>The absolute path to the repository root.</returns>
    private static string FindRepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "MComic.slnx")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate repository root containing MComic.slnx.");
    }

    /// <summary>
    /// Parses all <c>&lt;data&gt;</c> entries from a <c>.resx</c> file into a dictionary.
    /// </summary>
    /// <param name="filePath">The path to the <c>.resx</c> file.</param>
    /// <returns>A dictionary mapping resource names to values.</returns>
    private static Dictionary<string, string> ReadResxEntries(string filePath)
    {
        var doc = XDocument.Load(filePath);
        return doc.Root!
            .Elements("data")
            .ToDictionary(
                el => el.Attribute("name")!.Value,
                el => el.Element("value")?.Value ?? string.Empty,
                StringComparer.Ordinal);
    }
}
