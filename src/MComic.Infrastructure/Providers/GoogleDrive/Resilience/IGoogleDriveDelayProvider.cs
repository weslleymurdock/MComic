namespace MComic.Infrastructure.Providers.GoogleDrive.Resilience;

/// <summary>
/// Provides asynchronous delay operations for retry backoff in a testable manner.
/// </summary>
public interface IGoogleDriveDelayProvider
{
    /// <summary>
    /// Delays execution asynchronously for the specified duration unless canceled.
    /// </summary>
    /// <param name="delay">The duration to wait.</param>
    /// <param name="cancellationToken">The token used to cancel the delay.</param>
    /// <returns>A task representing the asynchronous delay.</returns>
    Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken);
}

/// <summary>
/// Default <see cref="IGoogleDriveDelayProvider"/> implementation backed by <see cref="Task.Delay(TimeSpan, CancellationToken)"/>.
/// </summary>
public sealed class SystemGoogleDriveDelayProvider : IGoogleDriveDelayProvider
{
    /// <inheritdoc />
    public Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken)
    {
        return Task.Delay(delay, cancellationToken);
    }
}
