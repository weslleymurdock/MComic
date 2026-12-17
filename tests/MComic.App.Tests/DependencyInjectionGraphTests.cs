using MComic.Application.DependencyInjection;
using MComic.App.Tests.TestHelpers;
using MComic.Infrastructure.DependencyInjection;
using MComic.Reader.DependencyInjection;
using MComic.Services.Covers;
using MComic.Services.Downloads;
using MComic.Services.Interaction;
using MComic.Services.Localization;
using MComic.Services.Navigation;
using MComic.Services.Providers;
using MComic.Services.Settings;
using MComic.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace MComic.App.Tests;

/// <summary>
/// Validates that the complete Application, Infrastructure, Reader, and Presentation
/// dependency injection graph resolves without missing registrations or captive dependencies.
/// </summary>
public sealed class DependencyInjectionGraphTests
{
    /// <summary>
    /// Verifies that every presentation service and ViewModel resolves cleanly with strict container validation enabled.
    /// </summary>
    [Fact]
    public async Task ServiceCollection_ResolvesCompletePresentationAndCoreGraph()
    {
        var services = new ServiceCollection();

        services.AddMComicApplication();
        services.AddMComicInfrastructure();
        services.AddMComicReader();

        services.AddSingleton<ILocalizationService, LocalizationService>();
        services.AddSingleton<IPreferencesStore, InMemoryPreferencesStore>();
        services.AddSingleton(Substitute.For<IThemeService>());
        services.AddSingleton<IAppSettingsService, AppSettingsService>();
        services.AddSingleton(Substitute.For<INavigationService>());
        services.AddSingleton(Substitute.For<IDialogService>());
        services.AddSingleton<IUiDispatcher, ImmediateUiDispatcher>();
        services.AddSingleton<IDownloadTrackerService, DownloadTrackerService>();
        services.AddSingleton<IComicCoverService, ComicCoverService>();
        services.AddSingleton<IProviderConfigurationStatusService, ProviderConfigurationStatusService>();

        services.AddTransient<HomeViewModel>();
        services.AddTransient<LibraryViewModel>();
        services.AddTransient<DiscoverViewModel>();
        services.AddTransient<ComicDetailsViewModel>();
        services.AddTransient<DownloadsViewModel>();
        services.AddTransient<SettingsViewModel>();
        services.AddTransient<ReaderViewModel>();

        await using var provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateOnBuild = true,
            ValidateScopes = true,
        });

        Assert.NotNull(provider.GetRequiredService<HomeViewModel>());
        Assert.NotNull(provider.GetRequiredService<LibraryViewModel>());
        Assert.NotNull(provider.GetRequiredService<DiscoverViewModel>());
        Assert.NotNull(provider.GetRequiredService<ComicDetailsViewModel>());
        Assert.NotNull(provider.GetRequiredService<DownloadsViewModel>());
        Assert.NotNull(provider.GetRequiredService<SettingsViewModel>());
        Assert.NotNull(provider.GetRequiredService<ReaderViewModel>());
    }
}
