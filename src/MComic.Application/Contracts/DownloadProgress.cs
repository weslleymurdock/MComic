namespace MComic.Application.Contracts;

/// <summary>
/// Represents progress updates reported during a comic content download operation.
/// </summary>
/// <param name="BytesDownloaded">The number of bytes downloaded so far.</param>
/// <param name="TotalBytes">The total expected size in bytes, if known by the provider.</param>
public sealed record DownloadProgress(long BytesDownloaded, long? TotalBytes = null)
{
    /// <summary>
    /// Gets the completion percentage (<c>0.0</c> to <c>100.0</c>) when <see cref="TotalBytes"/> is known and greater than zero; otherwise, <see langword="null"/>.
    /// </summary>
    public double? Percentage => TotalBytes is > 0
        ? Math.Clamp(Math.Round((BytesDownloaded / (double)TotalBytes.Value) * 100.0, 2, MidpointRounding.AwayFromZero), 0.0, 100.0)
        : null;
}
