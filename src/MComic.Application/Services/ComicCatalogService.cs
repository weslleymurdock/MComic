using MComic.Application.Abstractions.Common;
using MComic.Application.Abstractions.Persistence;
using MComic.Application.Abstractions.Providers;
using MComic.Application.Abstractions.Storage;
using MComic.Application.Contracts;
using MComic.Application.Exceptions;
using MComic.Domain.ValueObjects;

namespace MComic.Application.Services;

/// <summary>
/// Provides comic catalog operations for retrieving collections, detailed comic information, and publication metadata.
/// </summary>
/// <param name="libraryRepository">The repository storing library comics and collections.</param>
/// <param name="localStorage">The local storage abstraction used to check offline availability.</param>
/// <param name="providerRegistry">The registry used to resolve providers for optional metadata refresh.</param>
/// <param name="dateTimeProvider">The clock provider used for timestamps.</param>
public sealed class ComicCatalogService(
    IComicLibraryRepository libraryRepository,
    ILocalComicStorage localStorage,
    IComicProviderRegistry providerRegistry,
    IDateTimeProvider dateTimeProvider) : IComicCatalogService
{
    /// <inheritdoc />
    public async Task<GetCollectionsResponse> GetCollectionsAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var collections = await libraryRepository.GetCollectionsAsync(cancellationToken)
            .ConfigureAwait(false);

        var dtos = collections
            .Select(ContractMapper.ToCollectionDto)
            .ToList()
            .AsReadOnly();

        return new GetCollectionsResponse(dtos);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ComicDetailsDto>> GetLibraryComicsAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var comics = await libraryRepository.GetAllComicsAsync(cancellationToken)
            .ConfigureAwait(false);
        var localContents = await localStorage.GetAllLocalContentAsync(cancellationToken)
            .ConfigureAwait(false);

        var offlineIds = localContents
            .Select(content => content.ComicId)
            .ToHashSet();

        return comics
            .Select(comic => ContractMapper.ToDetailsDto(comic, offlineIds.Contains(comic.Id)))
            .ToList()
            .AsReadOnly();
    }

    /// <inheritdoc />
    public async Task<ComicDetailsDto> GetComicDetailsAsync(
        string comicId,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var id = ParseComicId(comicId);
        var comic = await libraryRepository.GetComicByIdAsync(id, cancellationToken)
            .ConfigureAwait(false);

        if (comic is null)
        {
            throw new NotFoundException("ComicBook", id.Value);
        }

        var isAvailableOffline = await localStorage.ExistsAsync(id, cancellationToken)
            .ConfigureAwait(false);

        return ContractMapper.ToDetailsDto(comic, isAvailableOffline);
    }

    /// <inheritdoc />
    public async Task<ComicMetadataDto> GetComicMetadataAsync(
        string comicId,
        bool refreshFromProvider,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var id = ParseComicId(comicId);
        var comic = await libraryRepository.GetComicByIdAsync(id, cancellationToken)
            .ConfigureAwait(false);

        if (comic is null)
        {
            throw new NotFoundException("ComicBook", id.Value);
        }

        if (refreshFromProvider)
        {
            var provider = providerRegistry.GetProvider(comic.ContentReference.ProviderId);
            var refreshedMetadata = await provider.GetMetadataAsync(comic.ContentReference, cancellationToken)
                .ConfigureAwait(false);

            comic.UpdateMetadata(refreshedMetadata, dateTimeProvider.UtcNow);
            await libraryRepository.SaveComicAsync(comic, cancellationToken)
                .ConfigureAwait(false);
        }

        return ContractMapper.ToMetadataDto(comic.Metadata);
    }

    /// <summary>
    /// Validates and converts a raw comic identifier string into a <see cref="ComicId"/>.
    /// </summary>
    /// <param name="comicId">The raw comic identifier string.</param>
    /// <returns>A validated <see cref="ComicId"/>.</returns>
    /// <exception cref="ValidationException">Thrown when <paramref name="comicId"/> is null, empty, or whitespace.</exception>
    private static ComicId ParseComicId(string comicId)
    {
        if (string.IsNullOrWhiteSpace(comicId))
        {
            throw new ValidationException("ComicId cannot be null, empty, or whitespace.");
        }

        return ComicId.Create(comicId);
    }
}
