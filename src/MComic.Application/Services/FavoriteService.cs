using MComic.Application.Abstractions.Common;
using MComic.Application.Abstractions.Persistence;
using MComic.Application.Contracts;
using MComic.Application.Exceptions;
using MComic.Domain.ValueObjects;

namespace MComic.Application.Services;

/// <summary>
/// Manages favorite comic book state transitions and queries against the library repository.
/// </summary>
/// <param name="libraryRepository">The library repository storing comic books.</param>
/// <param name="dateTimeProvider">The clock provider used for modification timestamps.</param>
public sealed class FavoriteService(
    IComicLibraryRepository libraryRepository,
    IDateTimeProvider dateTimeProvider) : IFavoriteService
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<ComicSummaryDto>> GetFavoritesAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var favorites = await libraryRepository.GetFavoriteComicsAsync(cancellationToken)
            .ConfigureAwait(false);

        return favorites
            .Select(ContractMapper.ToSummaryDto)
            .ToList()
            .AsReadOnly();
    }

    /// <inheritdoc />
    public async Task<ComicSummaryDto> SetFavoriteAsync(
        SetFavoriteRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();

        if (string.IsNullOrWhiteSpace(request.ComicId))
        {
            throw new ValidationException("ComicId cannot be null, empty, or whitespace.");
        }

        var comicId = ComicId.Create(request.ComicId);
        var comic = await libraryRepository.GetComicByIdAsync(comicId, cancellationToken)
            .ConfigureAwait(false);

        if (comic is null)
        {
            throw new NotFoundException("ComicBook", comicId.Value);
        }

        comic.SetFavorite(request.IsFavorite, dateTimeProvider.UtcNow);
        await libraryRepository.SaveComicAsync(comic, cancellationToken)
            .ConfigureAwait(false);

        return ContractMapper.ToSummaryDto(comic);
    }
}
