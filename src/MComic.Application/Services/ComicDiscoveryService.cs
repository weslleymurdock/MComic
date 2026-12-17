using MComic.Application.Abstractions.Providers;
using MComic.Application.Contracts;
using MComic.Application.Exceptions;
using MComic.Domain.ValueObjects;

namespace MComic.Application.Services;

/// <summary>
/// Coordinates comic collection and comic book discovery across registered content providers.
/// </summary>
/// <param name="providerRegistry">The registry used to resolve content providers.</param>
public sealed class ComicDiscoveryService(
    IComicProviderRegistry providerRegistry) : IComicDiscoveryService
{
    /// <inheritdoc />
    public async Task<GetCollectionsResponse> DiscoverCollectionsAsync(
        GetCollectionsRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();

        if (!string.IsNullOrWhiteSpace(request.RootResourceId) && string.IsNullOrWhiteSpace(request.ProviderId))
        {
            throw new ValidationException(
                "ProviderId is required when RootResourceId is specified.");
        }

        var results = new List<ComicCollectionDto>();

        if (!string.IsNullOrWhiteSpace(request.ProviderId))
        {
            var provider = providerRegistry.GetProvider(request.ProviderId);
            var rootRef = string.IsNullOrWhiteSpace(request.RootResourceId)
                ? null
                : new ProviderContentReference(provider.ProviderId, request.RootResourceId);

            var collections = await provider.DiscoverCollectionsAsync(rootRef, cancellationToken)
                .ConfigureAwait(false);

            results.AddRange(collections.Select(ContractMapper.ToCollectionDto));
            return new GetCollectionsResponse(results.AsReadOnly());
        }

        foreach (var provider in providerRegistry.GetProviders())
        {
            cancellationToken.ThrowIfCancellationRequested();
            var collections = await provider.DiscoverCollectionsAsync(null, cancellationToken)
                .ConfigureAwait(false);

            results.AddRange(collections.Select(ContractMapper.ToCollectionDto));
        }

        return new GetCollectionsResponse(results.AsReadOnly());
    }

    /// <inheritdoc />
    public async Task<DiscoverComicsResponse> DiscoverComicsAsync(
        DiscoverComicsRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();

        if (string.IsNullOrWhiteSpace(request.ProviderId))
        {
            throw new ValidationException("ProviderId cannot be null, empty, or whitespace.");
        }

        if (string.IsNullOrWhiteSpace(request.CollectionResourceId))
        {
            throw new ValidationException("CollectionResourceId cannot be null, empty, or whitespace.");
        }

        var provider = providerRegistry.GetProvider(request.ProviderId);
        var collectionRef = new ProviderContentReference(provider.ProviderId, request.CollectionResourceId);

        var comics = await provider.DiscoverComicsAsync(collectionRef, cancellationToken)
            .ConfigureAwait(false);

        var summaries = comics
            .Select(ContractMapper.ToSummaryDto)
            .ToList()
            .AsReadOnly();

        return new DiscoverComicsResponse(
            provider.ProviderId,
            collectionRef.ResourceId,
            summaries);
    }
}
