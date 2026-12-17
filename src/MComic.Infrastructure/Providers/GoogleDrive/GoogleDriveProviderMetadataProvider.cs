using MComic.Application.Abstractions.Providers;
using Microsoft.Extensions.Options;

namespace MComic.Infrastructure.Providers.GoogleDrive;

/// <summary>
/// Exposes capabilities, non-sensitive configuration status, and public link validation for the
/// Google Drive public content provider without ever exposing configured API keys.
/// </summary>
/// <param name="options">The Google Drive provider configuration options.</param>
/// <param name="urlParser">The Google Drive public URL and identifier parser.</param>
public sealed class GoogleDriveProviderMetadataProvider(
    IOptions<GoogleDriveProviderOptions> options,
    IGoogleDriveUrlParser urlParser) : IComicProviderMetadataProvider
{
    /// <inheritdoc />
    public string ProviderId => GoogleDriveProviderConstants.ProviderId;

    /// <inheritdoc />
    public string DisplayName => GoogleDriveProviderConstants.DisplayName;

    /// <inheritdoc />
    public ComicProviderCapabilities Capabilities =>
        ComicProviderCapabilities.PublicFolderDiscovery |
        ComicProviderCapabilities.DirectFileDiscovery |
        ComicProviderCapabilities.MetadataRetrieval |
        ComicProviderCapabilities.ContentStreaming |
        ComicProviderCapabilities.OfflineDownload |
        ComicProviderCapabilities.ConfigurablePublicLink |
        ComicProviderCapabilities.RequiresApiKey;

    /// <inheritdoc />
    public ComicProviderConfigurationStatus GetConfigurationStatus()
    {
        var current = options.Value;
        var isConfigured = !string.IsNullOrWhiteSpace(current.ApiKey);
        var defaultPublicLink = string.IsNullOrWhiteSpace(current.DefaultRootFolderId)
            ? null
            : current.DefaultRootFolderId.Trim();

        return new ComicProviderConfigurationStatus(isConfigured, defaultPublicLink);
    }

    /// <inheritdoc />
    public bool ValidatePublicLink(string input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return false;
        }

        return urlParser.TryParse(input, out _);
    }
}
