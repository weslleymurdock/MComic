using MComic.Application.Abstractions.Persistence;
using MComic.Application.Abstractions.Reader;
using MComic.Application.Exceptions;
using MComic.Domain.ValueObjects;
using MComic.Reader.Sources;

namespace MComic.Reader.Services;

/// <summary>
/// Implements the Application-layer <see cref="IReaderContentProvider"/> contract using
/// <see cref="IComicContentSourceFactory"/> and <see cref="IComicLibraryRepository"/>.
/// </summary>
/// <param name="libraryRepository">The library repository used to resolve comic books.</param>
/// <param name="contentSourceFactory">The factory opening comic content sources.</param>
public sealed class ReaderContentProvider(
    IComicLibraryRepository libraryRepository,
    IComicContentSourceFactory contentSourceFactory) : IReaderContentProvider
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<ComicPage>> GetPagesAsync(
        ComicId comicId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(comicId.Value))
        {
            throw new ValidationException("ComicId must be initialized.");
        }

        cancellationToken.ThrowIfCancellationRequested();

        var comic = await libraryRepository.GetComicByIdAsync(comicId, cancellationToken)
            .ConfigureAwait(false)
            ?? throw new NotFoundException("ComicBook", comicId.Value);

        await using var source = await contentSourceFactory.OpenForComicAsync(comic, cancellationToken)
            .ConfigureAwait(false);

        var existingByKey = comic.Pages.ToDictionary(
            page => page.ResourceKey,
            page => page.ExternalReference,
            StringComparer.Ordinal);

        var pages = new List<ComicPage>(source.Pages.Count);
        foreach (var page in source.Pages)
        {
            existingByKey.TryGetValue(page.ResourceKey, out var externalReference);
            pages.Add(new ComicPage(
                Index: page.Index,
                ResourceKey: page.ResourceKey,
                Width: page.Width,
                Height: page.Height,
                ExternalReference: externalReference));
        }

        return pages.AsReadOnly();
    }

    /// <inheritdoc />
    public async Task<Stream> OpenPageAsync(
        ComicId comicId,
        int pageIndex,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(comicId.Value))
        {
            throw new ValidationException("ComicId must be initialized.");
        }

        cancellationToken.ThrowIfCancellationRequested();

        var comic = await libraryRepository.GetComicByIdAsync(comicId, cancellationToken)
            .ConfigureAwait(false)
            ?? throw new NotFoundException("ComicBook", comicId.Value);

        await using var source = await contentSourceFactory.OpenForComicAsync(comic, cancellationToken)
            .ConfigureAwait(false);

        return await source.OpenPageStreamAsync(pageIndex, cancellationToken).ConfigureAwait(false);
    }
}
