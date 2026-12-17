using MComic.Application.Abstractions.Common;
using MComic.Application.Abstractions.Persistence;
using MComic.Application.Contracts;
using MComic.Application.Exceptions;
using MComic.Application.Services;
using MComic.Domain.Entities;
using MComic.Domain.ValueObjects;
using MComic.Reader.Imaging;
using MComic.Reader.Models;
using MComic.Reader.Navigation;
using MComic.Reader.Sources;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MComic.Reader.Sessions;

/// <summary>
/// Coordinates opening comic content sources, synchronizing discovered page metadata,
/// restoring persisted reading progress, and constructing <see cref="IComicReaderSession"/> instances.
/// </summary>
/// <param name="libraryRepository">The library repository used to look up and update comic page counts.</param>
/// <param name="readingProgressService">The application service used to restore and persist reading progress.</param>
/// <param name="contentSourceFactory">The factory opening CBZ, local image folder, and provider-backed sources.</param>
/// <param name="imageInspector">The binary image header metadata inspector.</param>
/// <param name="dateTimeProvider">The clock provider used for timestamps and progress throttling.</param>
/// <param name="options">The reader configuration options.</param>
/// <param name="logger">The logger used for reader session diagnostics.</param>
public sealed class ComicReaderService(
    IComicLibraryRepository libraryRepository,
    IReadingProgressService readingProgressService,
    IComicContentSourceFactory contentSourceFactory,
    IImageMetadataInspector imageInspector,
    IDateTimeProvider dateTimeProvider,
    IOptions<ReaderOptions> options,
    ILogger<ComicReaderService> logger) : IComicReaderService
{
    /// <inheritdoc />
    public async Task<IComicReaderSession> OpenComicAsync(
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

        var source = await contentSourceFactory.OpenForComicAsync(comic, cancellationToken)
            .ConfigureAwait(false);

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            return await CreateSessionAsync(source, comic, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            await source.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <inheritdoc />
    public async Task<IComicReaderSession> OpenLocalCbzAsync(
        string filePath,
        ComicId? comicId = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        ComicBook? libraryComic = null;
        if (comicId is { } specifiedId && !string.IsNullOrWhiteSpace(specifiedId.Value))
        {
            libraryComic = await libraryRepository.GetComicByIdAsync(specifiedId, cancellationToken)
                .ConfigureAwait(false);
        }

        var source = await contentSourceFactory.OpenLocalCbzAsync(
                filePath,
                comicId,
                libraryComic?.Title,
                cancellationToken)
            .ConfigureAwait(false);

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            return await CreateSessionAsync(source, libraryComic, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            await source.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <inheritdoc />
    public async Task<IComicReaderSession> OpenLocalFileAsync(
        string filePath,
        ComicId? comicId = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        ComicBook? libraryComic = null;
        if (comicId is { } specifiedId && !string.IsNullOrWhiteSpace(specifiedId.Value))
        {
            libraryComic = await libraryRepository.GetComicByIdAsync(specifiedId, cancellationToken)
                .ConfigureAwait(false);
        }

        var source = await contentSourceFactory.OpenLocalFileAsync(
                filePath,
                comicId,
                libraryComic?.Title,
                cancellationToken)
            .ConfigureAwait(false);

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            return await CreateSessionAsync(source, libraryComic, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            await source.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <inheritdoc />
    public async Task<IComicReaderSession> OpenLocalImageFolderAsync(
        string directoryPath,
        ComicId? comicId = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        ComicBook? libraryComic = null;
        if (comicId is { } specifiedId && !string.IsNullOrWhiteSpace(specifiedId.Value))
        {
            libraryComic = await libraryRepository.GetComicByIdAsync(specifiedId, cancellationToken)
                .ConfigureAwait(false);
        }

        var source = await contentSourceFactory.OpenLocalImageFolderAsync(
                directoryPath,
                comicId,
                libraryComic?.Title,
                cancellationToken)
            .ConfigureAwait(false);

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            return await CreateSessionAsync(source, libraryComic, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            await source.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>
    /// Synchronizes library page counts when needed, restores reading progress, and builds a <see cref="ComicReaderSession"/>.
    /// </summary>
    /// <param name="source">The opened comic content source.</param>
    /// <param name="libraryComic">The associated library comic book, or <see langword="null"/> for ad-hoc local reads.</param>
    /// <param name="cancellationToken">The token used to cancel initialization.</param>
    /// <returns>An initialized <see cref="IComicReaderSession"/>.</returns>
    private async Task<IComicReaderSession> CreateSessionAsync(
        IComicContentSource source,
        ComicBook? libraryComic,
        CancellationToken cancellationToken)
    {
        var readerOptions = options.Value;
        var pageCount = source.Pages.Count;

        var initialPageIndex = 0;
        var initialDirection = readerOptions.DefaultReadingDirection;
        var initialHasStarted = false;
        var initialIsCompleted = false;
        var persistProgress = libraryComic is not null;

        if (libraryComic is not null)
        {
            ReadingProgressDto? savedProgress = null;
            try
            {
                savedProgress = await readingProgressService.GetProgressAsync(libraryComic.Id.Value, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (NotFoundException)
            {
                savedProgress = null;
            }

            if (savedProgress is not null)
            {
                initialDirection = Enum.IsDefined(savedProgress.ReadingDirection)
                    ? savedProgress.ReadingDirection
                    : readerOptions.DefaultReadingDirection;

                if (pageCount > 0)
                {
                    initialPageIndex = Math.Clamp(savedProgress.CurrentPageIndex, 0, pageCount - 1);
                    initialHasStarted = savedProgress.HasStarted;
                    initialIsCompleted = savedProgress.IsCompleted && initialPageIndex == pageCount - 1;
                }
            }

            await SynchronizeComicPagesIfChangedAsync(libraryComic, source, cancellationToken).ConfigureAwait(false);
        }

        var navigator = new ReaderNavigator(
            pageCount: pageCount,
            initialPageIndex: initialPageIndex,
            initialDirection: initialDirection,
            initialMode: readerOptions.DefaultReadingMode,
            initialHasStarted: initialHasStarted,
            initialIsCompleted: initialIsCompleted);

        return new ComicReaderSession(
            source,
            navigator,
            imageInspector,
            readingProgressService,
            dateTimeProvider,
            readerOptions,
            persistProgress,
            logger);
    }

    /// <summary>
    /// Updates the persisted <see cref="ComicBook"/> page list when the inspected source reports a different page count,
    /// ensuring subsequent <see cref="IReadingProgressService"/> updates validate against the real page count.
    /// </summary>
    /// <param name="comic">The library comic book entity.</param>
    /// <param name="source">The inspected comic content source.</param>
    /// <param name="cancellationToken">The token used to cancel the save.</param>
    private async Task SynchronizeComicPagesIfChangedAsync(
        ComicBook comic,
        IComicContentSource source,
        CancellationToken cancellationToken)
    {
        if (comic.PageCount == source.Pages.Count && comic.Pages.Count == source.Pages.Count)
        {
            return;
        }

        var existingByKey = comic.Pages.ToDictionary(
            page => page.ResourceKey,
            page => page.ExternalReference,
            StringComparer.Ordinal);

        var updatedPages = new List<ComicPage>(source.Pages.Count);
        foreach (var page in source.Pages)
        {
            existingByKey.TryGetValue(page.ResourceKey, out var externalReference);
            updatedPages.Add(new ComicPage(
                Index: page.Index,
                ResourceKey: page.ResourceKey,
                Width: page.Width,
                Height: page.Height,
                ExternalReference: externalReference));
        }

        comic.SetPages(updatedPages, dateTimeProvider.UtcNow);
        await libraryRepository.SaveComicAsync(comic, cancellationToken).ConfigureAwait(false);
    }
}
