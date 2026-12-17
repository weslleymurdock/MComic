using MComic.Application.Abstractions.Common;
using MComic.Application.Abstractions.Persistence;
using MComic.Application.Contracts;
using MComic.Application.Exceptions;
using MComic.Domain.Entities;
using MComic.Domain.ValueObjects;

namespace MComic.Application.Services;

/// <summary>
/// Coordinates reading progress queries and domain-validated state transitions across library and progress repositories.
/// </summary>
/// <param name="libraryRepository">The library repository storing comic books.</param>
/// <param name="readingProgressRepository">The dedicated reading progress repository.</param>
/// <param name="dateTimeProvider">The clock provider used for progress timestamps.</param>
public sealed class ReadingProgressService(
    IComicLibraryRepository libraryRepository,
    IReadingProgressRepository readingProgressRepository,
    IDateTimeProvider dateTimeProvider) : IReadingProgressService
{
    /// <inheritdoc />
    public async Task<ReadingProgressDto> GetProgressAsync(
        string comicId,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var id = ParseComicId(comicId);
        var savedProgress = await readingProgressRepository.GetByComicIdAsync(id, cancellationToken)
            .ConfigureAwait(false);

        if (savedProgress is not null)
        {
            return ContractMapper.ToReadingProgressDto(savedProgress);
        }

        var comic = await GetRequiredComicAsync(id, cancellationToken).ConfigureAwait(false);
        return ContractMapper.ToReadingProgressDto(comic.ReadingProgress);
    }

    /// <inheritdoc />
    public async Task<ReadingProgressDto> UpdateProgressAsync(
        UpdateReadingProgressRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();

        var id = ParseComicId(request.ComicId);
        var comic = await GetRequiredComicAsync(id, cancellationToken).ConfigureAwait(false);

        var now = dateTimeProvider.UtcNow;
        comic.UpdateReadingProgress(request.PageIndex, request.LastPosition, now, request.ReadingDirection);

        await PersistProgressAsync(comic, cancellationToken).ConfigureAwait(false);
        return ContractMapper.ToReadingProgressDto(comic.ReadingProgress);
    }

    /// <inheritdoc />
    public async Task<ReadingProgressDto> MarkAsCompletedAsync(
        string comicId,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var id = ParseComicId(comicId);
        var comic = await GetRequiredComicAsync(id, cancellationToken).ConfigureAwait(false);

        comic.MarkAsCompleted(dateTimeProvider.UtcNow);
        await PersistProgressAsync(comic, cancellationToken).ConfigureAwait(false);
        return ContractMapper.ToReadingProgressDto(comic.ReadingProgress);
    }

    /// <inheritdoc />
    public async Task<ReadingProgressDto> ResetProgressAsync(
        string comicId,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var id = ParseComicId(comicId);
        var comic = await GetRequiredComicAsync(id, cancellationToken).ConfigureAwait(false);

        comic.ResetReadingProgress(dateTimeProvider.UtcNow);
        await PersistProgressAsync(comic, cancellationToken).ConfigureAwait(false);
        return ContractMapper.ToReadingProgressDto(comic.ReadingProgress);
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

    /// <summary>
    /// Retrieves a required comic book from the library repository or throws <see cref="NotFoundException"/>.
    /// </summary>
    /// <param name="comicId">The validated comic identifier.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>The retrieved <see cref="ComicBook"/>.</returns>
    /// <exception cref="NotFoundException">Thrown when the comic book does not exist.</exception>
    private async Task<ComicBook> GetRequiredComicAsync(ComicId comicId, CancellationToken cancellationToken)
    {
        var comic = await libraryRepository.GetComicByIdAsync(comicId, cancellationToken)
            .ConfigureAwait(false);

        return comic ?? throw new NotFoundException("ComicBook", comicId.Value);
    }

    /// <summary>
    /// Persists the updated reading progress to both the dedicated progress repository and the library repository.
    /// </summary>
    /// <param name="comic">The comic book whose reading progress was updated.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A task representing the asynchronous persistence operation.</returns>
    private async Task PersistProgressAsync(ComicBook comic, CancellationToken cancellationToken)
    {
        await readingProgressRepository.SaveAsync(comic.ReadingProgress, cancellationToken)
            .ConfigureAwait(false);
        await libraryRepository.SaveComicAsync(comic, cancellationToken)
            .ConfigureAwait(false);
    }
}
