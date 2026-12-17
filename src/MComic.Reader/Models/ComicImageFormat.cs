namespace MComic.Reader.Models;

/// <summary>
/// Represents the validated binary image format of a comic page.
/// </summary>
public enum ComicImageFormat
{
    /// <summary>
    /// An unrecognized or unsupported image format.
    /// </summary>
    Unknown = 0,

    /// <summary>
    /// Joint Photographic Experts Group (<c>.jpg</c>, <c>.jpeg</c>) image format.
    /// </summary>
    Jpeg = 1,

    /// <summary>
    /// Portable Network Graphics (<c>.png</c>) image format.
    /// </summary>
    Png = 2,

    /// <summary>
    /// WebP (<c>.webp</c>) image format.
    /// </summary>
    WebP = 3,
}
