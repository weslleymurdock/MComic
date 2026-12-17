namespace MComic.Models;

/// <summary>
/// Represents the user-selectable visual theme preference for the application.
/// </summary>
public enum AppThemePreference
{
    /// <summary>
    /// Follows the operating system's current light or dark appearance.
    /// </summary>
    System = 0,

    /// <summary>
    /// Forces the light theme.
    /// </summary>
    Light = 1,

    /// <summary>
    /// Forces the dark theme.
    /// </summary>
    Dark = 2,
}

/// <summary>
/// Represents how a comic page image is fitted to the reader viewport.
/// </summary>
public enum ReaderFitMode
{
    /// <summary>
    /// Scales the page to fit the viewport width.
    /// </summary>
    FitWidth = 0,

    /// <summary>
    /// Scales the page to fit the viewport height.
    /// </summary>
    FitHeight = 1,

    /// <summary>
    /// Displays the page at its original aspect ratio without forced edge fitting.
    /// </summary>
    Original = 2,
}

/// <summary>
/// Represents the active filter applied to the local comic library screen.
/// </summary>
public enum LibraryFilterOption
{
    /// <summary>
    /// Displays all comics stored in the local library.
    /// </summary>
    All = 0,

    /// <summary>
    /// Displays only comics marked as favorites.
    /// </summary>
    Favorites = 1,

    /// <summary>
    /// Displays only comics downloaded for offline reading.
    /// </summary>
    Downloaded = 2,
}

/// <summary>
/// Represents the sorting order applied to the local comic library screen.
/// </summary>
public enum LibrarySortOption
{
    /// <summary>
    /// Sorts comics alphabetically by title.
    /// </summary>
    Title = 0,

    /// <summary>
    /// Sorts comics by creation timestamp descending.
    /// </summary>
    RecentlyAdded = 1,

    /// <summary>
    /// Sorts comics by last reading progress timestamp descending.
    /// </summary>
    RecentlyRead = 2,
}

/// <summary>
/// Represents the visual layout mode for the local comic library screen.
/// </summary>
public enum LibraryLayoutMode
{
    /// <summary>
    /// Displays comics in a responsive multi-column card grid.
    /// </summary>
    Grid = 0,

    /// <summary>
    /// Displays comics in a single-column detailed list.
    /// </summary>
    List = 1,
}

/// <summary>
/// Represents the presentation status of an in-memory tracked download operation.
/// </summary>
public enum DownloadItemStatus
{
    /// <summary>
    /// The download is currently transferring bytes.
    /// </summary>
    Downloading = 0,

    /// <summary>
    /// The download completed and is stored locally.
    /// </summary>
    Completed = 1,

    /// <summary>
    /// The download failed and may be retried.
    /// </summary>
    Failed = 2,

    /// <summary>
    /// The download was canceled by the user.
    /// </summary>
    Canceled = 3,
}
