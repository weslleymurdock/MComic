using MComic.Services.Interaction;

namespace MComic.Services.Platform;

/// <summary>
/// Implements <see cref="IDialogService"/> using .NET MAUI Shell alerts and <see cref="SemanticScreenReader"/>.
/// </summary>
public sealed class MauiDialogService : IDialogService
{
    /// <inheritdoc />
    public Task<bool> ConfirmAsync(string title, string message, string accept, string cancel)
    {
        return MainThread.InvokeOnMainThreadAsync(async () =>
        {
            if (Shell.Current is null)
            {
                return false;
            }

            return await Shell.Current.DisplayAlertAsync(title, message, accept, cancel);
        });
    }

    /// <inheritdoc />
    public void Announce(string message)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return;
        }

        MainThread.BeginInvokeOnMainThread(() =>
        {
            try
            {
                SemanticScreenReader.Default.Announce(message);
            }
            catch
            {
                // Ignore unsupported platform screen-reader environments.
            }
        });
    }
}
