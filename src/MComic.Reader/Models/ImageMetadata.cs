namespace MComic.Reader.Models;

/// <summary>
/// Represents validated image header metadata extracted without decoding full pixel data.
/// </summary>
/// <param name="Format">The detected binary image format.</param>
/// <param name="Width">The image width in pixels.</param>
/// <param name="Height">The image height in pixels.</param>
/// <param name="SizeBytes">The optional total resource size in bytes.</param>
public sealed record ImageMetadata(
    ComicImageFormat Format,
    int Width,
    int Height,
    long? SizeBytes);
