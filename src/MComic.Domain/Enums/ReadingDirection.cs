namespace MComic.Domain.Enums;

/// <summary>
/// Represents the page progression direction used when reading a comic book.
/// </summary>
public enum ReadingDirection
{
    /// <summary>
    /// Pages progress horizontally from left to right.
    /// </summary>
    LeftToRight = 0,

    /// <summary>
    /// Pages progress horizontally from right to left (commonly used for manga).
    /// </summary>
    RightToLeft = 1,

    /// <summary>
    /// Pages progress vertically from top to bottom.
    /// </summary>
    Vertical = 2,
}
