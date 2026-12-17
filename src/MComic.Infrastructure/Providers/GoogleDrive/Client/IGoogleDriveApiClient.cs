using MComic.Infrastructure.Providers.GoogleDrive.Models;

namespace MComic.Infrastructure.Providers.GoogleDrive.Client;

/// <summary>
/// Defines low-level Google Drive API v3 operations for retrieving public metadata, listing folder contents, and streaming files.
/// </summary>
public interface IGoogleDriveApiClient
{
    /// <summary>
    /// Retrieves metadata for a publicly accessible Google Drive file or folder.
    /// </summary>
    /// <param name="fileId">The validated Google Drive file or folder identifier.</param>
    /// <param name="resourceKey">An optional resource key required for certain legacy public links.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>The Google Drive file or folder metadata DTO.</returns>
    Task<GoogleDriveFileDto> GetFileMetadataAsync(
        string fileId,
        string? resourceKey,
        CancellationToken cancellationToken);

    /// <summary>
    /// Lists all non-trashed direct children of a publicly accessible Google Drive folder, following pagination tokens and removing duplicates.
    /// </summary>
    /// <param name="folderId">The validated Google Drive folder identifier.</param>
    /// <param name="resourceKey">An optional resource key required for certain legacy public links.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>The deduplicated list of child items in the folder.</returns>
    Task<IReadOnlyList<GoogleDriveFileDto>> ListFolderChildrenAsync(
        string folderId,
        string? resourceKey,
        CancellationToken cancellationToken);

    /// <summary>
    /// Opens a streaming HTTP download for a publicly accessible Google Drive file without buffering the entire file in memory.
    /// </summary>
    /// <param name="fileId">The validated Google Drive file identifier.</param>
    /// <param name="resourceKey">An optional resource key required for certain legacy public links.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A <see cref="GoogleDriveContentStream"/> containing the readable stream and response headers.</returns>
    Task<GoogleDriveContentStream> OpenFileStreamAsync(
        string fileId,
        string? resourceKey,
        CancellationToken cancellationToken);
}
