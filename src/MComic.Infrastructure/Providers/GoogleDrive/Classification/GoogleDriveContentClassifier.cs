using MComic.Domain.Enums;
using MComic.Domain.ValueObjects;
using MComic.Infrastructure.Providers.GoogleDrive.Models;

namespace MComic.Infrastructure.Providers.GoogleDrive.Classification;

/// <summary>
/// Default classifier identifying supported comic formats, image pages, cover candidates, folders, and unsupported Google Drive files.
/// </summary>
public sealed class GoogleDriveContentClassifier : IGoogleDriveContentClassifier
{
    /// <summary>
    /// Defines supported standalone image file extensions.
    /// </summary>
    private static readonly HashSet<string> SupportedImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg",
        ".jpeg",
        ".png",
        ".webp",
        ".gif",
        ".bmp",
    };

    /// <summary>
    /// Defines supported standalone image MIME types.
    /// </summary>
    private static readonly HashSet<string> SupportedImageMimeTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "image/jpeg",
        "image/png",
        "image/webp",
        "image/gif",
        "image/bmp",
    };

    /// <summary>
    /// Defines unambiguous MIME types mapped to single-file <see cref="ComicFormat"/> values when the file name lacks a comic extension.
    /// </summary>
    private static readonly Dictionary<string, ComicFormat> ComicMimeTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["application/vnd.comicbook+zip"] = ComicFormat.Cbz,
        ["application/x-cbz"] = ComicFormat.Cbz,
        ["application/vnd.comicbook-rar"] = ComicFormat.Cbr,
        ["application/x-cbr"] = ComicFormat.Cbr,
        ["application/x-cb7"] = ComicFormat.Cb7,
        ["application/x-cbt"] = ComicFormat.Cbt,
        ["application/pdf"] = ComicFormat.Pdf,
    };

    /// <summary>
    /// Defines conventional base file names that indicate a folder or comic cover image.
    /// </summary>
    private static readonly HashSet<string> CoverBaseNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "cover",
        "folder",
        "poster",
        "thumbnail",
        "thumb",
        "front",
    };

    /// <inheritdoc />
    public bool IsFolder(GoogleDriveFileDto file)
    {
        ArgumentNullException.ThrowIfNull(file);
        return string.Equals(file.MimeType, GoogleDriveProviderConstants.FolderMimeType, StringComparison.OrdinalIgnoreCase);
    }

    /// <inheritdoc />
    public bool IsShortcut(GoogleDriveFileDto file)
    {
        ArgumentNullException.ThrowIfNull(file);
        return string.Equals(file.MimeType, GoogleDriveProviderConstants.ShortcutMimeType, StringComparison.OrdinalIgnoreCase);
    }

    /// <inheritdoc />
    public bool IsGoogleWorkspaceNativeFile(GoogleDriveFileDto file)
    {
        ArgumentNullException.ThrowIfNull(file);
        if (string.IsNullOrWhiteSpace(file.MimeType) || IsFolder(file) || IsShortcut(file))
        {
            return false;
        }

        return file.MimeType.StartsWith(
            GoogleDriveProviderConstants.GoogleAppsMimeTypePrefix,
            StringComparison.OrdinalIgnoreCase);
    }

    /// <inheritdoc />
    public ComicFormat ResolveComicFileFormat(GoogleDriveFileDto file)
    {
        ArgumentNullException.ThrowIfNull(file);

        if (IsFolder(file) || IsShortcut(file) || IsGoogleWorkspaceNativeFile(file))
        {
            return ComicFormat.Unknown;
        }

        var fromExtension = ComicFormatResolver.FromFileExtension(file.Name);
        if (fromExtension != ComicFormat.Unknown)
        {
            return fromExtension;
        }

        if (!string.IsNullOrWhiteSpace(file.MimeType) &&
            ComicMimeTypes.TryGetValue(file.MimeType.Trim(), out var fromMime))
        {
            return fromMime;
        }

        return ComicFormat.Unknown;
    }

    /// <inheritdoc />
    public bool IsSupportedImage(GoogleDriveFileDto file)
    {
        ArgumentNullException.ThrowIfNull(file);

        if (IsFolder(file) || IsShortcut(file) || IsGoogleWorkspaceNativeFile(file))
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(file.Name))
        {
            var extension = Path.GetExtension(file.Name.Trim());
            if (!string.IsNullOrEmpty(extension) && SupportedImageExtensions.Contains(extension))
            {
                return true;
            }
        }

        return !string.IsNullOrWhiteSpace(file.MimeType) &&
               SupportedImageMimeTypes.Contains(file.MimeType.Trim());
    }

    /// <inheritdoc />
    public bool IsPotentialCoverImage(GoogleDriveFileDto file)
    {
        ArgumentNullException.ThrowIfNull(file);

        if (!IsSupportedImage(file) || string.IsNullOrWhiteSpace(file.Name))
        {
            return false;
        }

        var baseName = Path.GetFileNameWithoutExtension(file.Name.Trim());
        if (string.IsNullOrWhiteSpace(baseName))
        {
            return false;
        }

        return CoverBaseNames.Contains(baseName) ||
               baseName.EndsWith(".cover", StringComparison.OrdinalIgnoreCase) ||
               baseName.EndsWith("_cover", StringComparison.OrdinalIgnoreCase) ||
               baseName.EndsWith("-cover", StringComparison.OrdinalIgnoreCase);
    }

    /// <inheritdoc />
    public GoogleDriveFileDto? FindMatchingCoverForComic(
        GoogleDriveFileDto comicFile,
        IReadOnlyList<GoogleDriveFileDto> siblingImages,
        bool isSingleComicInFolder)
    {
        ArgumentNullException.ThrowIfNull(comicFile);
        ArgumentNullException.ThrowIfNull(siblingImages);

        if (siblingImages.Count == 0)
        {
            return null;
        }

        var comicBaseName = string.IsNullOrWhiteSpace(comicFile.Name)
            ? string.Empty
            : Path.GetFileNameWithoutExtension(comicFile.Name.Trim());

        if (!string.IsNullOrWhiteSpace(comicBaseName))
        {
            // First priority: exact matching stem (e.g., "Issue 01.cbz" -> "Issue 01.jpg").
            foreach (var image in siblingImages)
            {
                if (string.IsNullOrWhiteSpace(image.Name))
                {
                    continue;
                }

                var imageBaseName = Path.GetFileNameWithoutExtension(image.Name.Trim());
                if (string.Equals(imageBaseName, comicBaseName, StringComparison.OrdinalIgnoreCase))
                {
                    return image;
                }
            }

            // Second priority: explicit cover suffix matching the comic stem (e.g., "Issue 01.cover.png").
            foreach (var image in siblingImages)
            {
                if (string.IsNullOrWhiteSpace(image.Name))
                {
                    continue;
                }

                var imageBaseName = Path.GetFileNameWithoutExtension(image.Name.Trim());
                if (string.Equals(imageBaseName, comicBaseName + ".cover", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(imageBaseName, comicBaseName + "_cover", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(imageBaseName, comicBaseName + "-cover", StringComparison.OrdinalIgnoreCase))
                {
                    return image;
                }
            }
        }

        // Third priority: folder-level cover image when the folder contains only a single comic file.
        if (isSingleComicInFolder)
        {
            foreach (var image in siblingImages)
            {
                if (IsPotentialCoverImage(image))
                {
                    return image;
                }
            }
        }

        return null;
    }
}
