namespace MComic.Domain.Enums;

/// <summary>
/// Represents the supported comic book content formats.
/// </summary>
public enum ComicFormat
{
    /// <summary>
    /// Indicates an unspecified or unsupported comic format.
    /// </summary>
    Unknown = 0,

    /// <summary>
    /// A ZIP-compressed comic archive (<c>.cbz</c>).
    /// </summary>
    Cbz = 1,

    /// <summary>
    /// A RAR-compressed comic archive (<c>.cbr</c>).
    /// </summary>
    Cbr = 2,

    /// <summary>
    /// A 7z-compressed comic archive (<c>.cb7</c>).
    /// </summary>
    Cb7 = 3,

    /// <summary>
    /// A TAR-packaged comic archive (<c>.cbt</c>).
    /// </summary>
    Cbt = 4,

    /// <summary>
    /// A Portable Document Format comic document (<c>.pdf</c>).
    /// </summary>
    Pdf = 5,

    /// <summary>
    /// A folder or collection of ordered image files representing comic pages.
    /// </summary>
    ImageFolder = 6,
}
