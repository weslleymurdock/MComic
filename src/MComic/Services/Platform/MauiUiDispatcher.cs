using MComic.Services.Interaction;

namespace MComic.Services.Platform;

/// <summary>
/// Implements <see cref="IUiDispatcher"/> using .NET MAUI <see cref="MainThread"/>.
/// </summary>
public sealed class MauiUiDispatcher : IUiDispatcher
{
    /// <inheritdoc />
    public void Dispatch(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);

        if (MainThread.IsMainThread)
        {
            action();
            return;
        }

        MainThread.BeginInvokeOnMainThread(action);
    }
}
