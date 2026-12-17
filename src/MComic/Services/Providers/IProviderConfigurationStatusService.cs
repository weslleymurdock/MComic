namespace MComic.Services.Providers;

/// <summary>
/// Reports non-sensitive configuration status for registered content providers without exposing secrets.
/// </summary>
public interface IProviderConfigurationStatusService
{
    /// <summary>
    /// Gets a value indicating whether the Google Drive public provider has a configured API key.
    /// </summary>
    bool IsGoogleDriveApiKeyConfigured { get; }
}
