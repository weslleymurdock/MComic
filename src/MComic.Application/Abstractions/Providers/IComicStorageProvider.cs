using MComic.Application.Contracts;
using MComic.Domain.ValueObjects;

namespace MComic.Application.Abstractions.Providers;

/// <summary>
/// Defines provider-independent content streaming and download operations.
/// </summary>
public interface IComicStorageProvider
{
    /// <summary>
    /// Gets the unique, case-insensitive identifier of this storage provider.
    /// </summary>
    string ProviderId { get; }

    /// <summary>
    /// Opens a readable stream for the specified remote or provider-hosted comic resource.
    /// </summary>
    /// <param name="resourceReference">The provider-scoped reference identifying the resource to read.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A readable stream for the comic resource. The caller is responsible for disposing the stream.</returns>
    Task<Stream> OpenReadAsync(
        ProviderContentReference resourceReference,
        CancellationToken cancellationToken);

    /// <summary>
    /// Downloads the specified comic resource into a destination stream while optionally reporting progress.
    /// </summary>
    /// <param name="resourceReference">The provider-scoped reference identifying the resource to download.</param>
    /// <param name="destination">The writable destination stream.</param>
    /// <param name="progress">An optional progress reporter receiving download progress updates.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A task that completes when the download finishes.</returns>
    Task DownloadAsync(
        ProviderContentReference resourceReference,
        Stream destination,
        IProgress<DownloadProgress>? progress,
        CancellationToken cancellationToken);
}
