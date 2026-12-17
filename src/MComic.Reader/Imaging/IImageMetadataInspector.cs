using MComic.Reader.Models;

namespace MComic.Reader.Imaging;

/// <summary>
/// Inspects comic page image streams to validate binary headers and extract dimensions without decoding full pixel data.
/// </summary>
public interface IImageMetadataInspector
{
    /// <summary>
    /// Determines whether the specified file name or path has a supported comic page image extension.
    /// </summary>
    /// <param name="fileNameOrPath">The file name or path to inspect.</param>
    /// <returns><see langword="true"/> if the extension is supported; otherwise, <see langword="false"/>.</returns>
    bool IsSupportedImageExtension(string? fileNameOrPath);

    /// <summary>
    /// Infers a candidate <see cref="ComicImageFormat"/> from a file name or extension before binary header validation.
    /// </summary>
    /// <param name="fileNameOrPath">The file name or path to inspect.</param>
    /// <returns>The inferred <see cref="ComicImageFormat"/>, or <see cref="ComicImageFormat.Unknown"/> if unrecognized.</returns>
    ComicImageFormat InferFormatFromExtension(string? fileNameOrPath);

    /// <summary>
    /// Validates binary image headers and extracts image dimensions and format from a readable stream.
    /// </summary>
    /// <param name="stream">The readable image stream positioned at the beginning of the image payload.</param>
    /// <param name="knownSizeBytes">An optional known total byte size of the resource.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>The validated <see cref="ImageMetadata"/>.</returns>
    Task<ImageMetadata> InspectAsync(
        Stream stream,
        long? knownSizeBytes,
        CancellationToken cancellationToken);
}
