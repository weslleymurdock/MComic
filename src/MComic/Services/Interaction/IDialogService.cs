namespace MComic.Services.Interaction;

/// <summary>
/// Abstracts user confirmation dialogs and assistive technology announcements.
/// </summary>
public interface IDialogService
{
    /// <summary>
    /// Displays a confirmation dialog for destructive or important actions.
    /// </summary>
    /// <param name="title">The localized dialog title.</param>
    /// <param name="message">The localized dialog body text.</param>
    /// <param name="accept">The localized accept button label.</param>
    /// <param name="cancel">The localized cancel button label.</param>
    /// <returns><see langword="true"/> if the user confirmed; otherwise, <see langword="false"/>.</returns>
    Task<bool> ConfirmAsync(string title, string message, string accept, string cancel);

    /// <summary>
    /// Announces an important status outcome to screen readers when supported by the platform.
    /// </summary>
    /// <param name="message">The localized announcement text.</param>
    void Announce(string message);
}
