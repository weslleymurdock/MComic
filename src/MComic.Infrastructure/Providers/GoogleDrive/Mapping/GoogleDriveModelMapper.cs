using System.Globalization;
using MComic.Domain.Entities;
using MComic.Domain.Enums;
using MComic.Domain.ValueObjects;
using MComic.Infrastructure.Providers.GoogleDrive.Models;

namespace MComic.Infrastructure.Providers.GoogleDrive.Mapping;

/// <summary>
/// Default mapper converting Google Drive API v3 DTOs into provider-independent Domain entities and value objects.
/// </summary>
public sealed class GoogleDriveModelMapper : IGoogleDriveModelMapper
{
    /// <inheritdoc />
    public GoogleDriveFileMetadata ExtractFileMetadata(GoogleDriveFileDto file)
    {
        ArgumentNullException.ThrowIfNull(file);

        var id = string.IsNullOrWhiteSpace(file.Id) ? "unknown" : file.Id.Trim();
        var sanitizedName = SanitizeFileName(file.Name, id);
        var mimeType = NormalizeOptionalText(file.MimeType);
        var sizeBytes = file.Size is >= 0 ? file.Size : null;
        var parentFolderId = file.Parents?.FirstOrDefault(p => !string.IsNullOrWhiteSpace(p))?.Trim();
        var webViewUri = ParseAbsoluteHttpUri(file.WebViewLink);
        var canDownload = ResolveCanDownload(file);
        var md5 = NormalizeOptionalText(file.Md5Checksum);
        var description = NormalizeOptionalText(file.Description);
        var width = file.ImageMediaMetadata?.Width is > 0 ? file.ImageMediaMetadata.Width : null;
        var height = file.ImageMediaMetadata?.Height is > 0 ? file.ImageMediaMetadata.Height : null;

        return new GoogleDriveFileMetadata(
            id,
            sanitizedName,
            mimeType,
            sizeBytes,
            file.ModifiedTime,
            parentFolderId,
            webViewUri,
            canDownload,
            md5,
            description,
            width,
            height);
    }

    /// <inheritdoc />
    public ComicCollection MapToCollection(GoogleDriveFileDto folder)
    {
        var metadata = ExtractFileMetadata(folder);
        var sourceReference = CreateContentReference(metadata.Id, metadata.WebViewUri);
        var collectionId = CollectionId.Create($"{GoogleDriveProviderConstants.ProviderId}:{metadata.Id}");

        return new ComicCollection(
            collectionId,
            metadata.Name,
            metadata.Description,
            sourceReference);
    }

    /// <inheritdoc />
    public ComicBook MapFileToComicBook(
        GoogleDriveFileDto file,
        ComicFormat format,
        GoogleDriveFileDto? coverImage,
        DateTimeOffset fallbackTimestamp)
    {
        var metadata = ExtractFileMetadata(file);
        var comicId = ComicId.Create($"{GoogleDriveProviderConstants.ProviderId}:{metadata.Id}");
        var contentReference = CreateContentReference(metadata.Id, metadata.WebViewUri);
        var coverReference = coverImage is null ? null : CreateCoverReference(coverImage);
        var title = ExtractDisplayTitle(metadata.Name);
        var fileInfo = new ComicFileInfo(
            metadata.Name,
            format,
            metadata.SizeBytes,
            metadata.MimeType,
            metadata.Md5Checksum);

        var comicMetadata = MapToComicMetadata(file);
        var createdAt = metadata.ModifiedTime ?? fallbackTimestamp;

        return new ComicBook(
            comicId,
            title,
            contentReference,
            fileInfo,
            createdAt,
            metadata.Description,
            coverReference,
            declaredPageCount: 0,
            metadata: comicMetadata);
    }

    /// <inheritdoc />
    public ComicBook MapImageFolderToComicBook(
        GoogleDriveFileDto folder,
        IReadOnlyList<GoogleDriveFileDto> orderedImages,
        GoogleDriveFileDto? coverImage,
        DateTimeOffset fallbackTimestamp)
    {
        ArgumentNullException.ThrowIfNull(orderedImages);

        var folderMetadata = ExtractFileMetadata(folder);
        var comicId = ComicId.Create($"{GoogleDriveProviderConstants.ProviderId}:{folderMetadata.Id}");
        var contentReference = CreateContentReference(folderMetadata.Id, folderMetadata.WebViewUri);

        long totalSize = 0;
        var hasKnownSize = false;
        var pages = new List<ComicPage>(orderedImages.Count);

        for (var i = 0; i < orderedImages.Count; i++)
        {
            var imageMetadata = ExtractFileMetadata(orderedImages[i]);
            if (imageMetadata.SizeBytes is { } bytes)
            {
                totalSize += bytes;
                hasKnownSize = true;
            }

            var pageReference = CreateContentReference(imageMetadata.Id, imageMetadata.WebViewUri);
            pages.Add(new ComicPage(
                Index: i,
                ResourceKey: imageMetadata.Name,
                Width: imageMetadata.ImageWidth,
                Height: imageMetadata.ImageHeight,
                ExternalReference: pageReference));
        }

        var selectedCover = coverImage ?? (orderedImages.Count > 0 ? orderedImages[0] : null);
        var coverReference = selectedCover is null ? null : CreateCoverReference(selectedCover);

        var fileInfo = new ComicFileInfo(
            folderMetadata.Name,
            ComicFormat.ImageFolder,
            hasKnownSize ? totalSize : null,
            folderMetadata.MimeType);

        var comicMetadata = MapToComicMetadata(folder);
        var createdAt = folderMetadata.ModifiedTime ?? fallbackTimestamp;

        var comicBook = new ComicBook(
            comicId,
            folderMetadata.Name,
            contentReference,
            fileInfo,
            createdAt,
            folderMetadata.Description,
            coverReference,
            declaredPageCount: pages.Count,
            metadata: comicMetadata);

        if (pages.Count > 0)
        {
            comicBook.SetPages(pages, createdAt);
        }

        return comicBook;
    }

    /// <inheritdoc />
    public ComicMetadata MapToComicMetadata(GoogleDriveFileDto file)
    {
        var metadata = ExtractFileMetadata(file);
        if (metadata.Description is null)
        {
            return ComicMetadata.Empty;
        }

        return new ComicMetadata(summary: metadata.Description);
    }

    /// <inheritdoc />
    public int CompareNaturalNames(string? left, string? right)
    {
        var a = left ?? string.Empty;
        var b = right ?? string.Empty;

        var i = 0;
        var j = 0;

        while (i < a.Length && j < b.Length)
        {
            if (char.IsDigit(a[i]) && char.IsDigit(b[j]))
            {
                var startA = i;
                while (i < a.Length && char.IsDigit(a[i]))
                {
                    i++;
                }

                var startB = j;
                while (j < b.Length && char.IsDigit(b[j]))
                {
                    j++;
                }

                var numSpanA = a.AsSpan(startA, i - startA).TrimStart('0');
                var numSpanB = b.AsSpan(startB, j - startB).TrimStart('0');

                var lengthComparison = numSpanA.Length.CompareTo(numSpanB.Length);
                if (lengthComparison != 0)
                {
                    return lengthComparison;
                }

                var digitComparison = numSpanA.CompareTo(numSpanB, StringComparison.Ordinal);
                if (digitComparison != 0)
                {
                    return digitComparison;
                }

                // Tie-break on leading zero count for deterministic ordering.
                var rawLengthComparison = (i - startA).CompareTo(j - startB);
                if (rawLengthComparison != 0)
                {
                    return rawLengthComparison;
                }

                continue;
            }

            var charA = char.ToUpper(a[i], CultureInfo.InvariantCulture);
            var charB = char.ToUpper(b[j], CultureInfo.InvariantCulture);
            if (charA != charB)
            {
                return charA.CompareTo(charB);
            }

            i++;
            j++;
        }

        return a.Length.CompareTo(b.Length);
    }

    /// <summary>
    /// Creates a provider-independent <see cref="ProviderContentReference"/> for a Google Drive item.
    /// </summary>
    /// <param name="resourceId">The Google Drive file or folder identifier.</param>
    /// <param name="webViewUri">The optional absolute web view URI.</param>
    /// <returns>A validated <see cref="ProviderContentReference"/>.</returns>
    private static ProviderContentReference CreateContentReference(string resourceId, Uri? webViewUri)
    {
        return new ProviderContentReference(
            GoogleDriveProviderConstants.ProviderId,
            resourceId,
            webViewUri);
    }

    /// <summary>
    /// Creates a <see cref="ProviderContentReference"/> for a cover image DTO.
    /// </summary>
    /// <param name="coverImage">The cover image DTO.</param>
    /// <returns>A validated <see cref="ProviderContentReference"/>.</returns>
    private ProviderContentReference CreateCoverReference(GoogleDriveFileDto coverImage)
    {
        var metadata = ExtractFileMetadata(coverImage);
        return CreateContentReference(metadata.Id, metadata.WebViewUri);
    }

    /// <summary>
    /// Determines whether a Google Drive item is downloadable based on its capabilities and MIME type.
    /// </summary>
    /// <param name="file">The Google Drive file DTO.</param>
    /// <returns><see langword="true"/> if the file is considered downloadable; otherwise, <see langword="false"/>.</returns>
    private static bool ResolveCanDownload(GoogleDriveFileDto file)
    {
        if (file.Capabilities?.CanDownload is { } explicitCapability)
        {
            return explicitCapability;
        }

        if (string.IsNullOrWhiteSpace(file.MimeType))
        {
            return true;
        }

        return !file.MimeType.StartsWith(
            GoogleDriveProviderConstants.GoogleAppsMimeTypePrefix,
            StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Sanitizes an untrusted remote file or folder name so it cannot contain path traversal segments or path separators.
    /// </summary>
    /// <param name="name">The raw name returned by Google Drive.</param>
    /// <param name="fallbackId">The fallback identifier used when <paramref name="name"/> is empty after sanitization.</param>
    /// <returns>A safe, non-empty file or folder name.</returns>
    private static string SanitizeFileName(string? name, string fallbackId)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return fallbackId;
        }

        var cleaned = name.Trim()
            .Replace('/', '_')
            .Replace('\\', '_')
            .Replace("..", "_", StringComparison.Ordinal);

        return string.IsNullOrWhiteSpace(cleaned) ? fallbackId : cleaned;
    }

    /// <summary>
    /// Extracts a human-readable comic title from a sanitized file name by removing the file extension when present.
    /// </summary>
    /// <param name="fileName">The sanitized file name.</param>
    /// <returns>The derived comic title.</returns>
    private static string ExtractDisplayTitle(string fileName)
    {
        var withoutExtension = Path.GetFileNameWithoutExtension(fileName);
        return string.IsNullOrWhiteSpace(withoutExtension) ? fileName : withoutExtension.Trim();
    }

    /// <summary>
    /// Parses an optional URI string and accepts only absolute HTTP or HTTPS URIs.
    /// </summary>
    /// <param name="uriText">The candidate URI string.</param>
    /// <returns>An absolute HTTP/HTTPS <see cref="Uri"/>, or <see langword="null"/> if invalid.</returns>
    private static Uri? ParseAbsoluteHttpUri(string? uriText)
    {
        if (string.IsNullOrWhiteSpace(uriText))
        {
            return null;
        }

        if (Uri.TryCreate(uriText.Trim(), UriKind.Absolute, out var uri) &&
            (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp))
        {
            return uri;
        }

        return null;
    }

    /// <summary>
    /// Trims optional text and converts whitespace-only strings to <see langword="null"/>.
    /// </summary>
    /// <param name="value">The optional text value.</param>
    /// <returns>The trimmed string, or <see langword="null"/>.</returns>
    private static string? NormalizeOptionalText(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
