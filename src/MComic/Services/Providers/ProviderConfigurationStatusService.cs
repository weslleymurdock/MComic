using MComic.Infrastructure.Providers.GoogleDrive;
using Microsoft.Extensions.Options;

namespace MComic.Services.Providers;

/// <summary>
/// Inspects <see cref="GoogleDriveProviderOptions"/> to expose whether an API key is configured
/// without ever returning or logging the secret key value.
/// </summary>
/// <param name="googleDriveOptions">The configured Google Drive provider options.</param>
public sealed class ProviderConfigurationStatusService(
    IOptions<GoogleDriveProviderOptions> googleDriveOptions) : IProviderConfigurationStatusService
{
    /// <inheritdoc />
    public bool IsGoogleDriveApiKeyConfigured =>
        !string.IsNullOrWhiteSpace(googleDriveOptions.Value.ApiKey);
}
