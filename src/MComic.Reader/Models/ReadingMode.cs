namespace MComic.Reader.Models;

/// <summary>
/// Represents the logical page presentation mode tracked by the reader engine independently of UI controls.
/// </summary>
public enum ReadingMode
{
    /// <summary>
    /// Displays one page at a time with discrete page transitions.
    /// </summary>
    SinglePage = 0,

    /// <summary>
    /// Presents pages along a horizontal progression axis.
    /// </summary>
    Horizontal = 1,

    /// <summary>
    /// Presents pages along a vertical scrolling progression axis.
    /// </summary>
    Vertical = 2,
}
