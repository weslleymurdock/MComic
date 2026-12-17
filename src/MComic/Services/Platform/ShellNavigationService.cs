using MComic.Services.Navigation;

namespace MComic.Services.Platform;

/// <summary>
/// Implements <see cref="INavigationService"/> using .NET MAUI Shell routing while preventing duplicate detail pushes.
/// </summary>
public sealed class ShellNavigationService : INavigationService
{
    /// <summary>
    /// Serializes concurrent navigation transitions to prevent duplicate navigation stacks.
    /// </summary>
    private readonly SemaphoreSlim _navigationGate = new(1, 1);

    /// <inheritdoc />
    public Task OpenComicDetailsAsync(string comicId, CancellationToken cancellationToken = default)
    {
        return NavigateAsync(AppRoutes.BuildComicDetailsRoute(comicId), cancellationToken);
    }

    /// <inheritdoc />
    public Task OpenReaderAsync(string comicId, CancellationToken cancellationToken = default)
    {
        return NavigateAsync(AppRoutes.BuildReaderRoute(comicId), cancellationToken);
    }

    /// <inheritdoc />
    public Task SwitchToTabAsync(string tabRoute, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tabRoute);
        return NavigateAsync($"//{tabRoute}", cancellationToken);
    }

    /// <inheritdoc />
    public Task GoBackAsync(CancellationToken cancellationToken = default)
    {
        return NavigateAsync("..", cancellationToken);
    }

    /// <summary>
    /// Executes a serialized Shell navigation call on the main thread.
    /// </summary>
    /// <param name="route">The target Shell route string.</param>
    /// <param name="cancellationToken">The token used to cancel waiting for the navigation gate.</param>
    /// <returns>A task representing the navigation operation.</returns>
    private async Task NavigateAsync(string route, CancellationToken cancellationToken)
    {
        await _navigationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await MainThread.InvokeOnMainThreadAsync(async () =>
            {
                if (Shell.Current is null)
                {
                    return;
                }

                await Shell.Current.GoToAsync(route);
            });
        }
        finally
        {
            _navigationGate.Release();
        }
    }
}
