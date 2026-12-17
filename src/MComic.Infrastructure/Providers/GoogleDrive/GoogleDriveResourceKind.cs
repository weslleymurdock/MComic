namespace MComic.Infrastructure.Providers.GoogleDrive;

/// <summary>
/// Identifies the kind of Google Drive public resource inferred from a sharing URL or resource identifier.
/// </summary>
public enum GoogleDriveResourceKind
{
    /// <summary>
    /// The resource kind is not explicitly indicated by the input and must be determined from Google Drive metadata.
    /// </summary>
    Unknown = 0,

    /// <summary>
    /// The URL explicitly references a Google Drive folder.
    /// </summary>
    Folder = 1,

    /// <summary>
    /// The URL explicitly references a Google Drive file view or edit page.
    /// </summary>
    File = 2,

    /// <summary>
    /// The URL references a Google Drive direct download or user-content endpoint.
    /// </summary>
    DirectDownload = 3,
}
