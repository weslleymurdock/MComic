using MComic.Domain.Enums;
using MComic.Infrastructure.Providers.GoogleDrive.Models;

namespace MComic.Infrastructure.Providers.GoogleDrive.Classification;

/// <summary>
/// Classifies Google Drive items into folders, supported comic formats, supported page images, potential covers, or unsupported files.
/// </summary>
public interface IGoogleDriveContentClassifier
{
    /// <summary>
    /// Determines whether the specified Google Drive item is a folder.
    /// </summary>
    /// <param name="file">The Google Drive item metadata.</param>
    /// <returns><see langword="true"/> if the item is a folder; otherwise, <see langword="false"/>.</returns>
    bool IsFolder(GoogleDriveFileDto file);

    /// <summary>
    /// Determines whether the specified Google Drive item is a shortcut.
    /// </summary>
    /// <param name="file">The Google Drive item metadata.</param>
    /// <returns><see langword="true"/> if the item is a Google Drive shortcut; otherwise, <see langword="false"/>.</returns>
    bool IsShortcut(GoogleDriveFileDto file);

    /// <summary>
    /// Determines whether the specified Google Drive item is a native Google Workspace document (excluding folders and shortcuts).
    /// </summary>
    /// <param name="file">The Google Drive item metadata.</param>
    /// <returns><see langword="true"/> if the item is a native Google Workspace document; otherwise, <see langword="false"/>.</returns>
    bool IsGoogleWorkspaceNativeFile(GoogleDriveFileDto file);

    /// <summary>
    /// Resolves a supported single-file <see cref="ComicFormat"/> (<c>CBZ</c>, <c>CBR</c>, <c>CB7</c>, <c>CBT</c>, or <c>PDF</c>) from file metadata.
    /// </summary>
    /// <param name="file">The Google Drive item metadata.</param>
    /// <returns>The resolved <see cref="ComicFormat"/>, or <see cref="ComicFormat.Unknown"/> if not a supported single-file comic format.</returns>
    ComicFormat ResolveComicFileFormat(GoogleDriveFileDto file);

    /// <summary>
    /// Determines whether the specified Google Drive item is a supported standalone image file.
    /// </summary>
    /// <param name="file">The Google Drive item metadata.</param>
    /// <returns><see langword="true"/> if the item is a supported image file; otherwise, <see langword="false"/>.</returns>
    bool IsSupportedImage(GoogleDriveFileDto file);

    /// <summary>
    /// Determines whether the specified image item follows common comic cover naming conventions (for example, <c>cover.jpg</c> or <c>folder.png</c>).
    /// </summary>
    /// <param name="file">The Google Drive item metadata.</param>
    /// <returns><see langword="true"/> if the item is a likely cover image; otherwise, <see langword="false"/>.</returns>
    bool IsPotentialCoverImage(GoogleDriveFileDto file);

    /// <summary>
    /// Finds the best matching sibling cover image for a comic file within the same folder, if available.
    /// </summary>
    /// <param name="comicFile">The comic archive or PDF file.</param>
    /// <param name="siblingImages">All supported image files located in the same folder.</param>
    /// <param name="isSingleComicInFolder">Indicates whether <paramref name="comicFile"/> is the only comic file in its parent folder.</param>
    /// <returns>The matching cover image item, or <see langword="null"/> if no suitable cover was found.</returns>
    GoogleDriveFileDto? FindMatchingCoverForComic(
        GoogleDriveFileDto comicFile,
        IReadOnlyList<GoogleDriveFileDto> siblingImages,
        bool isSingleComicInFolder);
}
