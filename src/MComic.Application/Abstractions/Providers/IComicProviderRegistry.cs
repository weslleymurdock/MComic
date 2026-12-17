using MComic.Application.Exceptions;

namespace MComic.Application.Abstractions.Providers;

/// <summary>
/// Resolves registered comic discovery and storage providers by their provider identifier.
/// </summary>
public interface IComicProviderRegistry
{
    /// <summary>
    /// Returns all registered comic discovery providers.
    /// </summary>
    /// <returns>A read-only list of registered <see cref="IComicProvider"/> instances.</returns>
    IReadOnlyList<IComicProvider> GetProviders();

    /// <summary>
    /// Retrieves a registered comic discovery provider by its identifier.
    /// </summary>
    /// <param name="providerId">The unique provider identifier.</param>
    /// <returns>The matching <see cref="IComicProvider"/>.</returns>
    /// <exception cref="ProviderNotFoundException">Thrown when no provider is registered with <paramref name="providerId"/>.</exception>
    IComicProvider GetProvider(string providerId);

    /// <summary>
    /// Attempts to retrieve a registered comic discovery provider by its identifier.
    /// </summary>
    /// <param name="providerId">The unique provider identifier.</param>
    /// <param name="provider">The resolved provider when found; otherwise, <see langword="null"/>.</param>
    /// <returns><see langword="true"/> if a matching provider was found; otherwise, <see langword="false"/>.</returns>
    bool TryGetProvider(string providerId, out IComicProvider? provider);

    /// <summary>
    /// Retrieves a registered comic storage provider by its identifier.
    /// </summary>
    /// <param name="providerId">The unique provider identifier.</param>
    /// <returns>The matching <see cref="IComicStorageProvider"/>.</returns>
    /// <exception cref="ProviderNotFoundException">Thrown when no storage provider is registered with <paramref name="providerId"/>.</exception>
    IComicStorageProvider GetStorageProvider(string providerId);

    /// <summary>
    /// Attempts to retrieve a registered comic storage provider by its identifier.
    /// </summary>
    /// <param name="providerId">The unique provider identifier.</param>
    /// <param name="storageProvider">The resolved storage provider when found; otherwise, <see langword="null"/>.</param>
    /// <returns><see langword="true"/> if a matching storage provider was found; otherwise, <see langword="false"/>.</returns>
    bool TryGetStorageProvider(string providerId, out IComicStorageProvider? storageProvider);

    /// <summary>
    /// Returns all registered comic storage providers in deterministic order.
    /// </summary>
    /// <returns>A read-only list of registered <see cref="IComicStorageProvider"/> instances.</returns>
    IReadOnlyList<IComicStorageProvider> GetStorageProviders();

    /// <summary>
    /// Attempts to retrieve a registered provider metadata descriptor provider by its identifier.
    /// </summary>
    /// <param name="providerId">The unique provider identifier.</param>
    /// <param name="metadataProvider">The resolved metadata provider when found; otherwise, <see langword="null"/>.</param>
    /// <returns><see langword="true"/> if a matching metadata provider was found; otherwise, <see langword="false"/>.</returns>
    bool TryGetMetadataProvider(string providerId, out IComicProviderMetadataProvider? metadataProvider);
}
