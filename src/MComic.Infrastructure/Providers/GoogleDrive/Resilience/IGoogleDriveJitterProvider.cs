namespace MComic.Infrastructure.Providers.GoogleDrive.Resilience;

/// <summary>
/// Provides jitter factors in the range <c>[0.0, 1.0)</c> for retry backoff calculations.
/// </summary>
public interface IGoogleDriveJitterProvider
{
    /// <summary>
    /// Returns a jitter multiplier in the range <c>[0.0, 1.0)</c>.
    /// </summary>
    /// <returns>A double value greater than or equal to <c>0.0</c> and less than <c>1.0</c>.</returns>
    double NextJitterFactor();
}

/// <summary>
/// Default <see cref="IGoogleDriveJitterProvider"/> backed by <see cref="Random.Shared"/>.
/// </summary>
public sealed class RandomGoogleDriveJitterProvider : IGoogleDriveJitterProvider
{
    /// <inheritdoc />
    public double NextJitterFactor() => Random.Shared.NextDouble();
}
