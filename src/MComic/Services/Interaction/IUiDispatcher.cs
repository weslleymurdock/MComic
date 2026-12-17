namespace MComic.Services.Interaction;

/// <summary>
/// Abstracts dispatching UI state mutations onto the platform main thread.
/// </summary>
public interface IUiDispatcher
{
    /// <summary>
    /// Executes the specified action on the UI thread.
    /// </summary>
    /// <param name="action">The action to execute.</param>
    void Dispatch(Action action);
}
