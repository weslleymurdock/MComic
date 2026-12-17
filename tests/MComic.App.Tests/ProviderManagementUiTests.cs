using MComic.Application.Abstractions.Providers;
using MComic.Application.Abstractions.Storage;
using MComic.Application.Contracts;
using MComic.Application.Services;
using MComic.App.Tests.TestHelpers;
using MComic.Services.Covers;
using MComic.Services.Downloads;
using MComic.Services.Interaction;
using MComic.Services.Localization;
using MComic.Services.Navigation;
using MComic.Services.Providers;
using MComic.Services.Settings;
using MComic.ViewModels;
using NSubstitute;
using Xunit;

namespace MComic.App.Tests;

/// <summary>
/// Validates Stage 7 provider management UI behavior across <see cref="SettingsViewModel"/>
/// and <see cref="DiscoverViewModel"/>, including persistence, validation, and localization.
/// </summary>
public sealed class ProviderManagementUiTests
{
    /// <summary>
    /// Verifies that <see cref="SettingsViewModel"/> lists registered providers, persists enable/disable toggles,
    /// validates default public links, and updates localized provider strings when switching languages.
    /// </summary>
    [Fact]
    public async Task SettingsViewModel_ManagesProvidersPersistsStateAndLocalizesLabels()
    {
        var ct = TestContext.Current.CancellationToken;
        var preferences = new InMemoryPreferencesStore();
        var providerPrefs = new PreferencesComicProviderPreferenceStore(preferences);
        var localization = new LocalizationService();
        var themeService = Substitute.For<IThemeService>();
        var settingsService = new AppSettingsService(preferences, themeService, localization);

        var provider = Substitute.For<IComicProvider>();
        provider.ProviderId.Returns("google-drive");
        provider.DisplayName.Returns("Google Drive");

        var metadata = Substitute.For<IComicProviderMetadataProvider>();
        metadata.ProviderId.Returns("google-drive");
        metadata.DisplayName.Returns("Google Drive");
        metadata.Capabilities.Returns(
            ComicProviderCapabilities.PublicFolderDiscovery |
            ComicProviderCapabilities.OfflineDownload |
            ComicProviderCapabilities.ConfigurablePublicLink |
            ComicProviderCapabilities.RequiresApiKey);
        metadata.GetConfigurationStatus().Returns(new ComicProviderConfigurationStatus(IsConfigured: true));
        metadata.ValidatePublicLink(Arg.Any<string>())
            .Returns(call => call.Arg<string>().StartsWith("https://drive.google.com/", StringComparison.OrdinalIgnoreCase));

        var registry = new ComicProviderRegistry([provider], [], [metadata]);
        var stateService = new ComicProviderStateService(registry, providerPrefs);

        var cacheManagement = Substitute.For<ICacheManagementService>();
        cacheManagement.GetCacheSizeBytesAsync(ct).Returns(0L);
        var statusService = Substitute.For<IProviderConfigurationStatusService>();
        statusService.IsGoogleDriveApiKeyConfigured.Returns(true);

        var vm = new SettingsViewModel(
            settingsService,
            cacheManagement,
            statusService,
            Substitute.For<IDialogService>(),
            localization,
            new ImmediateUiDispatcher(),
            stateService);

        await vm.LoadAsync(ct);

        Assert.Single(vm.Providers);
        var card = vm.Providers[0];
        Assert.Equal("google-drive", card.ProviderId);
        Assert.True(card.IsEnabled);
        Assert.True(card.IsAvailable);
        Assert.Equal(localization.GetString("Settings_ProviderStatusAvailable"), card.AvailabilityLabel);

        // Invalid public link sets localized validation error and does not persist.
        card.PublicLinkInput = "https://invalid.example/folder";
        vm.SaveProviderPublicLinkCommand.Execute(card);
        Assert.True(card.HasValidationError);
        Assert.Null(providerPrefs.GetDefaultPublicLink("google-drive"));

        // Valid public link persists cleanly.
        card.PublicLinkInput = "https://drive.google.com/drive/folders/abc123";
        vm.SaveProviderPublicLinkCommand.Execute(card);
        Assert.False(card.HasValidationError);
        Assert.Equal("https://drive.google.com/drive/folders/abc123", providerPrefs.GetDefaultPublicLink("google-drive"));

        // Disabling provider persists without throwing and updates localized status.
        vm.ToggleProviderEnabledCommand.Execute(card);
        Assert.False(card.IsEnabled);
        Assert.False(providerPrefs.GetProviderEnabled("google-drive"));
        Assert.Equal(localization.GetString("Settings_ProviderStatusDisabled"), card.AvailabilityLabel);

        // Switching language updates provider labels live.
        vm.SelectedLanguageCode = "en-US";
        Assert.Equal("Disabled", card.AvailabilityLabel);
    }

    /// <summary>
    /// Verifies that <see cref="DiscoverViewModel"/> loads registered providers dynamically,
    /// pre-fills configured public links, and blocks discovery when the selected provider is disabled.
    /// </summary>
    [Fact]
    public async Task DiscoverViewModel_UsesProviderStateServiceForSelectionAndDisabledGuard()
    {
        var ct = TestContext.Current.CancellationToken;
        var localization = new LocalizationService();

        var provider = Substitute.For<IComicProvider>();
        provider.ProviderId.Returns("google-drive");
        provider.DisplayName.Returns("Google Drive");

        var metadata = Substitute.For<IComicProviderMetadataProvider>();
        metadata.ProviderId.Returns("google-drive");
        metadata.DisplayName.Returns("Google Drive");
        metadata.Capabilities.Returns(ComicProviderCapabilities.PublicFolderDiscovery | ComicProviderCapabilities.ConfigurablePublicLink);
        metadata.GetConfigurationStatus().Returns(
            new ComicProviderConfigurationStatus(IsConfigured: true, DefaultPublicLink: "folder-default-123"));
        metadata.ValidatePublicLink(Arg.Any<string>()).Returns(true);

        var registry = new ComicProviderRegistry([provider], [], [metadata]);
        var stateService = new ComicProviderStateService(registry);
        stateService.SetProviderEnabled("google-drive", false);

        var discoveryService = Substitute.For<IComicDiscoveryService>();
        var statusService = Substitute.For<IProviderConfigurationStatusService>();
        statusService.IsGoogleDriveApiKeyConfigured.Returns(true);

        var vm = new DiscoverViewModel(
            discoveryService,
            Substitute.For<IDownloadTrackerService>(),
            Substitute.For<IComicCoverService>(),
            Substitute.For<INavigationService>(),
            Substitute.For<IDialogService>(),
            statusService,
            localization,
            new ImmediateUiDispatcher(),
            stateService);

        vm.RefreshProviders();

        Assert.Single(vm.AvailableProviders);
        Assert.Equal("google-drive", vm.SelectedProviderId);
        Assert.True(vm.IsSelectedProviderDisabled);
        Assert.Equal("folder-default-123", vm.FolderUrl);

        await vm.DiscoverAsync(ct);

        Assert.True(vm.HasValidationError);
        Assert.Equal(localization.GetString("Discover_ProviderDisabledError"), vm.ValidationError);
        await discoveryService.DidNotReceive()
            .DiscoverCollectionsAsync(Arg.Any<GetCollectionsRequest>(), Arg.Any<CancellationToken>());
    }
}
