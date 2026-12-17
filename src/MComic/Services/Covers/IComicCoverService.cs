namespace MComic.Services.Covers;

/// <summary>
/// Loads comic cover image bytes lazily from registered storage providers with bounded memory caching.
/// </summary>
public interface IComicCoverService
{
    /// <summary>
    /// Retrieves cover image bytes for the specified provider and cover resource identifier, or <see langword="null"/> when unavailable.
    /// </summary>
    /// <param name="providerId">The content provider identifier.</param>
    /// <param name="coverResourceId">The provider-scoped cover resource identifier.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>The cover image bytes, or <see langword="null"/> if unavailable.</returns>
    Task<byte[]?> GetCoverBytesAsync(
        string providerId,
        string? coverResourceId,
        CancellationToken cancellationToken);
}
