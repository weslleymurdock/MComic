namespace MComic.Infrastructure.Providers.GoogleDrive;

/// <summary>
/// Defines well-known constants used by the Google Drive public content provider.
/// </summary>
public static class GoogleDriveProviderConstants
{
    /// <summary>
    /// The unique provider identifier used in <c>ProviderContentReference</c> and provider registration.
    /// </summary>
    public const string ProviderId = "google-drive";

    /// <summary>
    /// The human-readable technical display name for the Google Drive provider.
    /// </summary>
    public const string DisplayName = "Google Drive";

    /// <summary>
    /// The named <see cref="HttpClient"/> identifier registered for Google Drive API v3 requests.
    /// </summary>
    public const string HttpClientName = "MComic.GoogleDrive";

    /// <summary>
    /// The default Google Drive API v3 base URL.
    /// </summary>
    public const string DefaultApiBaseUrl = "https://www.googleapis.com/drive/v3/";

    /// <summary>
    /// The Google Drive MIME type representing a folder.
    /// </summary>
    public const string FolderMimeType = "application/vnd.google-apps.folder";

    /// <summary>
    /// The Google Drive MIME type representing a shortcut.
    /// </summary>
    public const string ShortcutMimeType = "application/vnd.google-apps.shortcut";

    /// <summary>
    /// The MIME type prefix used by Google Workspace native documents that cannot be downloaded as binary comic files.
    /// </summary>
    public const string GoogleAppsMimeTypePrefix = "application/vnd.google-apps.";
}
