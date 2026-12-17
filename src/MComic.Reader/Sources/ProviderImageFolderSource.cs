using MComic.Application.Abstractions.Providers;
using MComic.Application.Exceptions;
using MComic.Domain.Entities;
using MComic.Domain.Enums;
using MComic.Domain.ValueObjects;
using MComic.Reader.Caching;
using MComic.Reader.Imaging;
using MComic.Reader.Models;
using MComic.Reader.Ordering;

namespace MComic.Reader.Sources;

/// <summary>
/// Implements <see cref="IComicContentSource"/> over a provider-backed <see cref="ComicFormat.ImageFolder"/> comic
/// whose individual pages are referenced by <see cref="ProviderContentReference"/> entries and streamed on demand.
/// </summary>
/// <param name="comicId">The unique comic book identifier.</param>
/// <param name="title">The comic display title.</param>
/// <param name="pages">The deterministically ordered page descriptors.</param>
/// <param name="pageReferencesByIndex">The provider content references aligned with <paramref name="pages"/>.</param>
/// <param name="coverCandidate">The identified cover candidate, if any.</param>
/// <param name="providerRegistry">The registry used to resolve the storage provider for each page.</param>
/// <param name="pageCache">The disposable page cache used to stage streamed remote pages.</param>
/// <param name="maxPageBytes">The maximum permitted size in bytes for a single page.</param>
internal sealed class ProviderImageFolderSource(
    ComicId comicId,
    string title,
    IReadOnlyList<ReaderPageInfo> pages,
    IReadOnlyList<ProviderContentReference> pageReferencesByIndex,
    ReaderPageInfo? coverCandidate,
    IComicProviderRegistry providerRegistry,
    IReaderPageCache pageCache,
    long maxPageBytes) : IComicContentSource
{
    /// <summary>
    /// Tracks whether this content source has been disposed.
    /// </summary>
    private int _disposed;

    /// <inheritdoc />
    public ComicId ComicId { get; } = comicId;

    /// <inheritdoc />
    public string Title { get; } = title;

    /// <inheritdoc />
    public ComicFormat Format => ComicFormat.ImageFolder;

    /// <inheritdoc />
    public IReadOnlyList<ReaderPageInfo> Pages { get; } = pages;

    /// <inheritdoc />
    public ReaderPageInfo? CoverCandidate { get; } = coverCandidate;

    /// <summary>
    /// Creates a <see cref="ProviderImageFolderSource"/> from a <see cref="ComicBook"/> whose pages have provider references.
    /// </summary>
    /// <param name="comic">The comic book entity.</param>
    /// <param name="naturalComparer">The deterministic natural page order comparer.</param>
    /// <param name="imageInspector">The image extension inspector.</param>
    /// <param name="providerRegistry">The storage provider registry.</param>
    /// <param name="pageCache">The disposable page cache.</param>
    /// <param name="options">The reader configuration options.</param>
    /// <returns>An initialized <see cref="ProviderImageFolderSource"/>.</returns>
    public static ProviderImageFolderSource Create(
        ComicBook comic,
        INaturalPageOrderComparer naturalComparer,
        IImageMetadataInspector imageInspector,
        IComicProviderRegistry providerRegistry,
        IReaderPageCache pageCache,
        ReaderOptions options)
    {
        ArgumentNullException.ThrowIfNull(comic);

        var candidates = comic.Pages
            .Where(page => page.ExternalReference is not null &&
                           imageInspector.IsSupportedImageExtension(page.ResourceKey))
            .OrderBy(page => page.ResourceKey, naturalComparer)
            .ToList();

        var coverIndex = SelectCoverIndex(candidates);
        var pages = new List<ReaderPageInfo>(candidates.Count);
        var references = new List<ProviderContentReference>(candidates.Count);

        for (var i = 0; i < candidates.Count; i++)
        {
            var domainPage = candidates[i];
            var fileName = Path.GetFileName(domainPage.ResourceKey.Replace('\\', '/'));
            pages.Add(new ReaderPageInfo(
                Index: i,
                ResourceKey: domainPage.ResourceKey,
                FileName: string.IsNullOrWhiteSpace(fileName) ? domainPage.ResourceKey : fileName,
                Format: imageInspector.InferFormatFromExtension(domainPage.ResourceKey),
                Width: domainPage.Width,
                Height: domainPage.Height,
                SizeBytes: null,
                IsCoverCandidate: i == coverIndex));
            references.Add(domainPage.ExternalReference!);
        }

        var coverCandidate = coverIndex >= 0 ? pages[coverIndex] : null;
        return new ProviderImageFolderSource(
            comic.Id,
            comic.Title,
            pages.AsReadOnly(),
            references.AsReadOnly(),
            coverCandidate,
            providerRegistry,
            pageCache,
            options.MaxEntryUncompressedSizeBytes);
    }

    /// <inheritdoc />
    public async Task<Stream> OpenPageStreamAsync(int pageIndex, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        cancellationToken.ThrowIfCancellationRequested();

        if (pageIndex < 0 || pageIndex >= Pages.Count)
        {
            throw new ArgumentOutOfRangeException(
                nameof(pageIndex),
                pageIndex,
                $"Page index {pageIndex} is out of range for comic '{ComicId.Value}' with {Pages.Count} pages.");
        }

        var page = Pages[pageIndex];
        var cached = await pageCache.TryOpenCachedPageAsync(ComicId, page.ResourceKey, cancellationToken)
            .ConfigureAwait(false);
        if (cached is not null)
        {
            return cached;
        }

        var reference = pageReferencesByIndex[pageIndex];
        var storageProvider = providerRegistry.GetStorageProvider(reference.ProviderId);

        await using var remoteStream = await storageProvider.OpenReadAsync(reference, cancellationToken)
            .ConfigureAwait(false);

        if (remoteStream is null)
        {
            throw new NotFoundException("ComicPage", page.ResourceKey);
        }

        return await pageCache.StoreAndOpenPageAsync(
                ComicId,
                page.ResourceKey,
                remoteStream,
                maxPageBytes,
                cancellationToken)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        Interlocked.Exchange(ref _disposed, 1);
        return ValueTask.CompletedTask;
    }

    /// <summary>
    /// Selects the cover candidate index from ordered provider-backed pages.
    /// </summary>
    /// <param name="pages">The ordered list of domain pages.</param>
    /// <returns>The cover index, or <c>-1</c> if empty.</returns>
    private static int SelectCoverIndex(IReadOnlyList<ComicPage> pages)
    {
        if (pages.Count == 0)
        {
            return -1;
        }

        for (var i = 0; i < pages.Count; i++)
        {
            var stem = Path.GetFileNameWithoutExtension(pages[i].ResourceKey);
            if (string.Equals(stem, "cover", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(stem, "folder", StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return 0;
    }
}
