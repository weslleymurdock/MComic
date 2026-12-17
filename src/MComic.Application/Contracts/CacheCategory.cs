namespace MComic.Application.Contracts;

/// <summary>
/// Identifies the logical cache category for a disposable cached file.
/// </summary>
public enum CacheCategory
{
    /// <summary>
    /// Cached rendered or extracted comic page images.
    /// </summary>
    Pages = 0,

    /// <summary>
    /// Cached comic cover or page thumbnail images.
    /// </summary>
    Thumbnails = 1,

    /// <summary>
    /// Temporary files created during staging or download operations.
    /// </summary>
    Temporary = 2,
}
