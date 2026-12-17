namespace MComic.Services.Navigation;

/// <summary>
/// Abstracts application Shell navigation so ViewModels remain decoupled from static Shell APIs.
/// </summary>
public interface INavigationService
{
    /// <summary>
    /// Navigates to the Comic Details page for the specified comic book.
    /// </summary>
    /// <param name="comicId">The unique comic identifier.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A task representing the navigation operation.</returns>
    Task OpenComicDetailsAsync(string comicId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Navigates to the Comic Reader page for the specified comic book.
    /// </summary>
    /// <param name="comicId">The unique comic identifier.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A task representing the navigation operation.</returns>
    Task OpenReaderAsync(string comicId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Switches the active Shell tab to the specified primary destination route.
    /// </summary>
    /// <param name="tabRoute">One of the primary routes defined in <see cref="AppRoutes"/>.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A task representing the navigation operation.</returns>
    Task SwitchToTabAsync(string tabRoute, CancellationToken cancellationToken = default);

    /// <summary>
    /// Navigates back one level in the current Shell navigation stack.
    /// </summary>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A task representing the navigation operation.</returns>
    Task GoBackAsync(CancellationToken cancellationToken = default);
}
