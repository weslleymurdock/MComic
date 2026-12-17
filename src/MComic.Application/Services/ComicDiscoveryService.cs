using MComic.Application.Abstractions.Common;
using MComic.Application.Abstractions.Persistence;
using MComic.Application.Abstractions.Providers;
using MComic.Application.Contracts;
using MComic.Application.Exceptions;
using MComic.Domain.Entities;
using MComic.Domain.ValueObjects;

namespace MComic.Application.Services;

/// <summary>
/// Coordinates comic collection and comic book discovery across registered content providers,
/// synchronizing newly discovered items into the local library repository while preserving user state.
/// </summary>
/// <param name="providerRegistry">The registry used to resolve content providers.</param>
/// <param name="libraryRepository">Optional library repository used to persist discovered collections and comics.</param>
/// <param name="dateTimeProvider">Optional clock provider used for merge timestamps.</param>
public sealed class ComicDiscoveryService(
    IComicProviderRegistry providerRegistry,
    IComicLibraryRepository? libraryRepository = null,
    IDateTimeProvider? dateTimeProvider = null) : IComicDiscoveryService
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

            await PersistCollectionsAsync(collections, cancellationToken).ConfigureAwait(false);
            results.AddRange(collections.Select(ContractMapper.ToCollectionDto));
            return new GetCollectionsResponse(results.AsReadOnly());
        }

        foreach (var provider in providerRegistry.GetProviders())
        {
            cancellationToken.ThrowIfCancellationRequested();
            var collections = await provider.DiscoverCollectionsAsync(null, cancellationToken)
                .ConfigureAwait(false);

            await PersistCollectionsAsync(collections, cancellationToken).ConfigureAwait(false);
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

        var persistedComics = await PersistComicsAsync(comics, cancellationToken)
            .ConfigureAwait(false);

        var summaries = persistedComics
            .Select(ContractMapper.ToSummaryDto)
            .ToList()
            .AsReadOnly();

        return new DiscoverComicsResponse(
            provider.ProviderId,
            collectionRef.ResourceId,
            summaries);
    }

    /// <summary>
    /// Persists discovered collections to the local library repository when available.
    /// </summary>
    /// <param name="collections">The discovered collections.</param>
    /// <param name="cancellationToken">The token used to cancel persistence.</param>
    /// <returns>A task representing the asynchronous persistence operation.</returns>
    private async Task PersistCollectionsAsync(
        IReadOnlyList<ComicCollection> collections,
        CancellationToken cancellationToken)
    {
        if (libraryRepository is null || collections.Count == 0)
        {
            return;
        }

        foreach (var collection in collections)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await libraryRepository.SaveCollectionAsync(collection, cancellationToken)
                .ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Synchronizes discovered comics into the local library repository without duplicating existing records
    /// or overwriting user-owned state such as favorites, reading progress, or inspected page lists.
    /// </summary>
    /// <param name="discoveredComics">The comics returned by the content provider.</param>
    /// <param name="cancellationToken">The token used to cancel persistence.</param>
    /// <returns>The reconciled list of comic entities reflecting persisted user state.</returns>
    private async Task<IReadOnlyList<ComicBook>> PersistComicsAsync(
        IReadOnlyList<ComicBook> discoveredComics,
        CancellationToken cancellationToken)
    {
        if (libraryRepository is null || discoveredComics.Count == 0)
        {
            return discoveredComics;
        }

        var reconciled = new List<ComicBook>(discoveredComics.Count);
        var now = dateTimeProvider?.UtcNow ?? DateTimeOffset.UtcNow;

        foreach (var discovered in discoveredComics)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var existing = await libraryRepository.GetComicByIdAsync(discovered.Id, cancellationToken)
                .ConfigureAwait(false);

            if (existing is null)
            {
                await libraryRepository.SaveComicAsync(discovered, cancellationToken)
                    .ConfigureAwait(false);
                reconciled.Add(discovered);
                continue;
            }

            existing.UpdateDetails(discovered.Title, discovered.Description, now);
            existing.UpdateMetadata(discovered.Metadata, now);

            if (discovered.CoverReference is not null)
            {
                existing.SetCover(discovered.CoverReference, now);
            }

            if (discovered.SeriesId is { } seriesId)
            {
                existing.AssignToSeries(
                    seriesId,
                    discovered.VolumeNumber,
                    discovered.IssueNumber,
                    discovered.ReadingOrder,
                    now);
            }

            if (existing.Pages.Count == 0 && discovered.Pages.Count > 0)
            {
                existing.SetPages(discovered.Pages, now);
            }

            await libraryRepository.SaveComicAsync(existing, cancellationToken)
                .ConfigureAwait(false);
            reconciled.Add(existing);
        }

        return reconciled;
    }
}
