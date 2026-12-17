namespace MComic.Services.Navigation;

/// <summary>
/// Defines canonical Shell route names and query parameter keys used for application navigation.
/// </summary>
public static class AppRoutes
{
    /// <summary>
    /// Route for the primary Home tab.
    /// </summary>
    public const string Home = "home";

    /// <summary>
    /// Route for the primary Library tab.
    /// </summary>
    public const string Library = "library";

    /// <summary>
    /// Route for the primary Discover tab.
    /// </summary>
    public const string Discover = "discover";

    /// <summary>
    /// Route for the primary Downloads tab.
    /// </summary>
    public const string Downloads = "downloads";

    /// <summary>
    /// Route for the primary Settings tab.
    /// </summary>
    public const string Settings = "settings";

    /// <summary>
    /// Registered detail route for the Comic Details page.
    /// </summary>
    public const string ComicDetails = "comic-details";

    /// <summary>
    /// Registered detail route for the Comic Reader page.
    /// </summary>
    public const string Reader = "comic-reader";

    /// <summary>
    /// Query parameter name carrying a comic identifier.
    /// </summary>
    public const string ComicIdParameter = "comicId";

    /// <summary>
    /// Builds a properly URI-escaped Shell navigation route for the Comic Details screen.
    /// </summary>
    /// <param name="comicId">The comic identifier to pass.</param>
    /// <returns>The formatted Shell route string.</returns>
    public static string BuildComicDetailsRoute(string comicId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(comicId);
        return $"{ComicDetails}?{ComicIdParameter}={Uri.EscapeDataString(comicId)}";
    }

    /// <summary>
    /// Builds a properly URI-escaped Shell navigation route for the Comic Reader screen.
    /// </summary>
    /// <param name="comicId">The comic identifier to pass.</param>
    /// <returns>The formatted Shell route string.</returns>
    public static string BuildReaderRoute(string comicId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(comicId);
        return $"{Reader}?{ComicIdParameter}={Uri.EscapeDataString(comicId)}";
    }
}
