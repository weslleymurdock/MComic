using MComic.Domain.Entities;
using MComic.Domain.Enums;
using MComic.Domain.ValueObjects;
using MComic.Infrastructure.Providers.GoogleDrive.Models;

namespace MComic.Infrastructure.Providers.GoogleDrive.Mapping;

/// <summary>
/// Represents normalized Google Drive file metadata extracted from API v3 responses before mapping to provider-independent models.
/// </summary>
/// <param name="Id">The Google Drive file or folder identifier.</param>
/// <param name="Name">The sanitized display file or folder name.</param>
/// <param name="MimeType">The optional MIME type reported by Google Drive.</param>
/// <param name="SizeBytes">The optional non-negative file size in bytes.</param>
/// <param name="ModifiedTime">The optional last modified timestamp.</param>
/// <param name="ParentFolderId">The optional primary parent folder identifier.</param>
/// <param name="WebViewUri">The optional absolute Google Drive web view URI.</param>
/// <param name="CanDownload">Indicates whether Google Drive reports the file as downloadable.</param>
/// <param name="Md5Checksum">The optional MD5 content checksum.</param>
/// <param name="Description">The optional user-provided file description.</param>
/// <param name="ImageWidth">The optional image width in pixels.</param>
/// <param name="ImageHeight">The optional image height in pixels.</param>
public sealed record GoogleDriveFileMetadata(
    string Id,
    string Name,
    string? MimeType,
    long? SizeBytes,
    DateTimeOffset? ModifiedTime,
    string? ParentFolderId,
    Uri? WebViewUri,
    bool CanDownload,
    string? Md5Checksum,
    string? Description,
    int? ImageWidth,
    int? ImageHeight);

/// <summary>
/// Maps Google Drive API v3 DTOs into provider-independent Domain models while keeping Google-specific types inside Infrastructure.
/// </summary>
public interface IGoogleDriveModelMapper
{
    /// <summary>
    /// Extracts normalized, validated metadata from a Google Drive API v3 file DTO.
    /// </summary>
    /// <param name="file">The Google Drive file DTO.</param>
    /// <returns>The extracted <see cref="GoogleDriveFileMetadata"/>.</returns>
    GoogleDriveFileMetadata ExtractFileMetadata(GoogleDriveFileDto file);

    /// <summary>
    /// Maps a Google Drive folder DTO into a provider-independent <see cref="ComicCollection"/>.
    /// </summary>
    /// <param name="folder">The Google Drive folder DTO.</param>
    /// <returns>The mapped <see cref="ComicCollection"/>.</returns>
    ComicCollection MapToCollection(GoogleDriveFileDto folder);

    /// <summary>
    /// Maps a supported single-file comic DTO (<c>CBZ</c>, <c>CBR</c>, <c>CB7</c>, <c>CBT</c>, or <c>PDF</c>) into a <see cref="ComicBook"/>.
    /// </summary>
    /// <param name="file">The Google Drive comic file DTO.</param>
    /// <param name="format">The resolved comic format.</param>
    /// <param name="coverImage">An optional sibling cover image DTO.</param>
    /// <param name="fallbackTimestamp">The fallback timestamp used when <see cref="GoogleDriveFileDto.ModifiedTime"/> is absent.</param>
    /// <returns>The mapped <see cref="ComicBook"/>.</returns>
    ComicBook MapFileToComicBook(
        GoogleDriveFileDto file,
        ComicFormat format,
        GoogleDriveFileDto? coverImage,
        DateTimeOffset fallbackTimestamp);

    /// <summary>
    /// Maps a Google Drive folder containing ordered standalone image files into an <see cref="ComicFormat.ImageFolder"/> <see cref="ComicBook"/>.
    /// </summary>
    /// <param name="folder">The Google Drive folder DTO.</param>
    /// <param name="orderedImages">The ordered image file DTOs representing comic pages.</param>
    /// <param name="coverImage">An optional explicit cover image DTO; defaults to the first page image when omitted.</param>
    /// <param name="fallbackTimestamp">The fallback timestamp used when <see cref="GoogleDriveFileDto.ModifiedTime"/> is absent.</param>
    /// <returns>The mapped <see cref="ComicBook"/>.</returns>
    ComicBook MapImageFolderToComicBook(
        GoogleDriveFileDto folder,
        IReadOnlyList<GoogleDriveFileDto> orderedImages,
        GoogleDriveFileDto? coverImage,
        DateTimeOffset fallbackTimestamp);

    /// <summary>
    /// Maps a Google Drive file or folder DTO into a provider-independent <see cref="ComicMetadata"/> value object.
    /// </summary>
    /// <param name="file">The Google Drive file or folder DTO.</param>
    /// <returns>The mapped <see cref="ComicMetadata"/>.</returns>
    ComicMetadata MapToComicMetadata(GoogleDriveFileDto file);

    /// <summary>
    /// Compares two names using natural numeric ordering (for example, <c>page2.jpg</c> before <c>page10.jpg</c>).
    /// </summary>
    /// <param name="left">The first name to compare.</param>
    /// <param name="right">The second name to compare.</param>
    /// <returns>A negative value if <paramref name="left"/> precedes <paramref name="right"/>, zero if equal, or a positive value otherwise.</returns>
    int CompareNaturalNames(string? left, string? right);
}
