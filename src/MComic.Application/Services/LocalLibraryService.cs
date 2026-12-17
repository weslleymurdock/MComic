using MComic.Application.Abstractions.Storage;
using MComic.Application.Contracts;
using MComic.Application.Exceptions;
using MComic.Domain.ValueObjects;

namespace MComic.Application.Services;

/// <summary>
/// Provides access to locally stored comic content descriptors for offline library workflows.
/// </summary>
/// <param name="localStorage">The local comic storage abstraction.</param>
public sealed class LocalLibraryService(
    ILocalComicStorage localStorage) : ILocalLibraryService
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<LocalComicContent>> GetLocallyAvailableComicsAsync(
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return await localStorage.GetAllLocalContentAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<LocalComicContent> GetLocalComicContentAsync(
        string comicId,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var id = ParseComicId(comicId);
        var content = await localStorage.GetLocalContentAsync(id, cancellationToken).ConfigureAwait(false);

        return content ?? throw new NotFoundException("LocalComicContent", id.Value);
    }

    /// <inheritdoc />
    public async Task<bool> IsAvailableOfflineAsync(
        string comicId,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var id = ParseComicId(comicId);
        return await localStorage.ExistsAsync(id, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task RemoveLocalComicContentAsync(
        string comicId,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var id = ParseComicId(comicId);
        await localStorage.DeleteAsync(id, cancellationToken).ConfigureAwait(false);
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
