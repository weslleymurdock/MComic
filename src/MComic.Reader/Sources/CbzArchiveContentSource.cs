using System.IO.Compression;
using MComic.Domain.Enums;
using MComic.Domain.ValueObjects;
using MComic.Reader.Caching;
using MComic.Reader.Exceptions;
using MComic.Reader.Imaging;
using MComic.Reader.Models;
using MComic.Reader.Ordering;

namespace MComic.Reader.Sources;

/// <summary>
/// Implements <see cref="IComicContentSource"/> over a ZIP-based comic archive (<c>.cbz</c> or ZIP-packaged <c>.mcomic</c>)
/// without extracting the full archive, enforcing archive safety limits and thread-safe on-demand page streaming.
/// </summary>
/// <param name="comicId">The unique comic book identifier.</param>
/// <param name="title">The comic display title.</param>
/// <param name="format">The logical comic format (<see cref="ComicFormat.Cbz"/> or <see cref="ComicFormat.ImageFolder"/>).</param>
/// <param name="archiveStream">The seekable backing archive stream owned by this source.</param>
/// <param name="archive">The open read-only <see cref="ZipArchive"/> owned by this source.</param>
/// <param name="pages">The deterministically ordered list of validated image page descriptors.</param>
/// <param name="entryNamesByIndex">The original ZIP entry names aligned with <paramref name="pages"/>.</param>
/// <param name="coverCandidate">The identified cover candidate, if any.</param>
/// <param name="pageCache">The disposable page cache used to stage extracted pages safely.</param>
/// <param name="maxEntryUncompressedSizeBytes">The maximum permitted uncompressed size per page entry.</param>
internal sealed class CbzArchiveContentSource(
    ComicId comicId,
    string title,
    ComicFormat format,
    Stream archiveStream,
    ZipArchive archive,
    IReadOnlyList<ReaderPageInfo> pages,
    IReadOnlyList<string> entryNamesByIndex,
    ReaderPageInfo? coverCandidate,
    IReaderPageCache pageCache,
    long maxEntryUncompressedSizeBytes) : IComicContentSource
{
    /// <summary>
    /// Common operating-system metadata file names ignored during archive inspection.
    /// </summary>
    private static readonly HashSet<string> IgnoredMetadataFileNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ".DS_Store",
        "Thumbs.db",
        "desktop.ini",
    };

    /// <summary>
    /// Synchronizes access to the non-thread-safe <see cref="ZipArchive"/> instance.
    /// </summary>
    private readonly SemaphoreSlim _archiveLock = new(1, 1);

    /// <summary>
    /// Tracks whether this content source has been disposed.
    /// </summary>
    private int _disposed;

    /// <inheritdoc />
    public ComicId ComicId { get; } = comicId;

    /// <inheritdoc />
    public string Title { get; } = title;

    /// <inheritdoc />
    public ComicFormat Format { get; } = format;

    /// <inheritdoc />
    public IReadOnlyList<ReaderPageInfo> Pages { get; } = pages;

    /// <inheritdoc />
    public ReaderPageInfo? CoverCandidate { get; } = coverCandidate;

    /// <summary>
    /// Opens and inspects a ZIP-based comic archive stream without extracting its entries.
    /// </summary>
    /// <param name="comicId">The comic book identifier.</param>
    /// <param name="title">The comic display title.</param>
    /// <param name="format">The logical comic format.</param>
    /// <param name="archiveStream">The readable, seekable archive stream whose ownership transfers to the returned source on success.</param>
    /// <param name="naturalComparer">The deterministic natural page order comparer.</param>
    /// <param name="imageInspector">The image extension and format inspector.</param>
    /// <param name="pageCache">The disposable page cache.</param>
    /// <param name="options">The reader safety and caching options.</param>
    /// <param name="cancellationToken">The token used to cancel inspection.</param>
    /// <returns>An initialized <see cref="CbzArchiveContentSource"/>.</returns>
    public static CbzArchiveContentSource Open(
        ComicId comicId,
        string title,
        ComicFormat format,
        Stream archiveStream,
        INaturalPageOrderComparer naturalComparer,
        IImageMetadataInspector imageInspector,
        IReaderPageCache pageCache,
        ReaderOptions options,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(archiveStream);
        cancellationToken.ThrowIfCancellationRequested();

        ZipArchive? archive = null;
        try
        {
            archive = new ZipArchive(archiveStream, ZipArchiveMode.Read, leaveOpen: true);

            if (archive.Entries.Count > options.MaxArchiveEntries)
            {
                throw new CorruptArchiveException(
                    $"Archive contains {archive.Entries.Count} entries, exceeding the maximum allowed limit of {options.MaxArchiveEntries}.");
            }

            var candidates = new List<DiscoveredArchiveEntry>();
            long totalUncompressedBytes = 0;

            foreach (var entry in archive.Entries)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var normalizedPath = ValidateAndNormalizeEntryPath(entry.FullName);

                // Skip directory entries.
                if (string.IsNullOrEmpty(normalizedPath) || normalizedPath.EndsWith('/'))
                {
                    continue;
                }

                if (IsIgnoredSystemEntry(normalizedPath))
                {
                    continue;
                }

                var fileName = Path.GetFileName(normalizedPath);
                if (string.IsNullOrWhiteSpace(fileName) || !imageInspector.IsSupportedImageExtension(fileName))
                {
                    continue;
                }

                if (entry.Length < 0 || entry.Length > options.MaxEntryUncompressedSizeBytes)
                {
                    throw new CorruptArchiveException(
                        $"Archive entry '{normalizedPath}' declares an uncompressed size of {entry.Length} bytes, exceeding the maximum allowed limit of {options.MaxEntryUncompressedSizeBytes} bytes.");
                }

                totalUncompressedBytes += entry.Length;
                if (totalUncompressedBytes > options.MaxTotalUncompressedSizeBytes)
                {
                    throw new CorruptArchiveException(
                        $"Archive total uncompressed image size exceeds the maximum allowed limit of {options.MaxTotalUncompressedSizeBytes} bytes.");
                }

                candidates.Add(new DiscoveredArchiveEntry(
                    OriginalFullName: entry.FullName,
                    NormalizedPath: normalizedPath,
                    FileName: fileName,
                    Format: imageInspector.InferFormatFromExtension(fileName),
                    SizeBytes: entry.Length));
            }

            candidates.Sort((left, right) => naturalComparer.Compare(left.NormalizedPath, right.NormalizedPath));

            var coverIndex = SelectCoverCandidateIndex(candidates);
            var pages = new List<ReaderPageInfo>(candidates.Count);
            var entryNames = new List<string>(candidates.Count);

            for (var index = 0; index < candidates.Count; index++)
            {
                var item = candidates[index];
                pages.Add(new ReaderPageInfo(
                    Index: index,
                    ResourceKey: item.NormalizedPath,
                    FileName: item.FileName,
                    Format: item.Format,
                    Width: null,
                    Height: null,
                    SizeBytes: item.SizeBytes,
                    IsCoverCandidate: index == coverIndex));
                entryNames.Add(item.OriginalFullName);
            }

            var coverCandidate = coverIndex >= 0 ? pages[coverIndex] : null;
            return new CbzArchiveContentSource(
                comicId,
                title,
                format,
                archiveStream,
                archive,
                pages.AsReadOnly(),
                entryNames.AsReadOnly(),
                coverCandidate,
                pageCache,
                options.MaxEntryUncompressedSizeBytes);
        }
        catch (InvalidDataException ex)
        {
            archive?.Dispose();
            throw new CorruptArchiveException($"The comic archive for '{title}' is corrupted or not a valid ZIP/CBZ file.", ex);
        }
        catch
        {
            archive?.Dispose();
            throw;
        }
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

        await _archiveLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
            cancellationToken.ThrowIfCancellationRequested();

            // Re-check cache after acquiring lock in case a concurrent caller just staged it.
            cached = await pageCache.TryOpenCachedPageAsync(ComicId, page.ResourceKey, cancellationToken)
                .ConfigureAwait(false);
            if (cached is not null)
            {
                return cached;
            }

            var entryName = entryNamesByIndex[pageIndex];
            var entry = archive.GetEntry(entryName)
                ?? throw new CorruptArchiveException($"Archive entry '{page.ResourceKey}' could not be located.");

            try
            {
                await using var entryStream = entry.Open();
                return await pageCache.StoreAndOpenPageAsync(
                        ComicId,
                        page.ResourceKey,
                        entryStream,
                        maxEntryUncompressedSizeBytes,
                        cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (InvalidDataException ex)
            {
                throw new CorruptArchiveException(
                    $"Failed to decompress archive entry '{page.ResourceKey}'.",
                    ex);
            }
        }
        finally
        {
            _archiveLock.Release();
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        await _archiveLock.WaitAsync().ConfigureAwait(false);
        try
        {
            archive.Dispose();
            await archiveStream.DisposeAsync().ConfigureAwait(false);
        }
        finally
        {
            _archiveLock.Release();
            _archiveLock.Dispose();
        }
    }

    /// <summary>
    /// Validates a ZIP entry path against path traversal, rooted paths, drive prefixes, and illegal characters,
    /// returning a normalized forward-slash relative path.
    /// </summary>
    /// <param name="rawEntryName">The raw ZIP entry full name.</param>
    /// <returns>The validated, forward-slash normalized entry path.</returns>
    internal static string ValidateAndNormalizeEntryPath(string rawEntryName)
    {
        if (string.IsNullOrEmpty(rawEntryName))
        {
            throw new CorruptArchiveException("Archive contains an entry with an empty path.");
        }

        if (rawEntryName.Contains('\0'))
        {
            throw new CorruptArchiveException("Archive entry path contains an illegal null character.");
        }

        var normalized = rawEntryName.Replace('\\', '/');
        if (normalized.StartsWith('/') ||
            (normalized.Length >= 2 && char.IsLetter(normalized[0]) && normalized[1] == ':'))
        {
            throw new CorruptArchiveException(
                $"Archive entry '{rawEntryName}' uses an absolute or rooted path, which is not permitted.");
        }

        var segments = normalized.Split('/', StringSplitOptions.RemoveEmptyEntries);
        foreach (var segment in segments)
        {
            if (segment is "." or "..")
            {
                throw new CorruptArchiveException(
                    $"Archive entry '{rawEntryName}' contains a disallowed path traversal segment.");
            }
        }

        return normalized;
    }

    /// <summary>
    /// Determines whether a normalized archive path corresponds to operating-system metadata that should be ignored.
    /// </summary>
    /// <param name="normalizedPath">The forward-slash normalized entry path.</param>
    /// <returns><see langword="true"/> if the entry is OS metadata; otherwise, <see langword="false"/>.</returns>
    private static bool IsIgnoredSystemEntry(string normalizedPath)
    {
        var segments = normalizedPath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0)
        {
            return true;
        }

        if (segments.Any(segment => string.Equals(segment, "__MACOSX", StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        var fileName = segments[^1];
        return IgnoredMetadataFileNames.Contains(fileName) ||
               fileName.StartsWith("._", StringComparison.Ordinal);
    }

    /// <summary>
    /// Selects the index of the best cover candidate among ordered archive image entries.
    /// </summary>
    /// <param name="entries">The deterministically ordered list of image entries.</param>
    /// <returns>The zero-based cover index, or <c>-1</c> if <paramref name="entries"/> is empty.</returns>
    private static int SelectCoverCandidateIndex(IReadOnlyList<DiscoveredArchiveEntry> entries)
    {
        if (entries.Count == 0)
        {
            return -1;
        }

        for (var i = 0; i < entries.Count; i++)
        {
            var stem = Path.GetFileNameWithoutExtension(entries[i].FileName);
            if (string.Equals(stem, "cover", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(stem, "folder", StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return 0;
    }

    /// <summary>
    /// Represents a validated image entry discovered during archive inspection.
    /// </summary>
    /// <param name="OriginalFullName">The exact original ZIP entry name used to re-open the entry.</param>
    /// <param name="NormalizedPath">The forward-slash normalized relative path used for ordering and cache keys.</param>
    /// <param name="FileName">The leaf file name.</param>
    /// <param name="Format">The inferred image format.</param>
    /// <param name="SizeBytes">The declared uncompressed size in bytes.</param>
    private sealed record DiscoveredArchiveEntry(
        string OriginalFullName,
        string NormalizedPath,
        string FileName,
        ComicImageFormat Format,
        long SizeBytes);
}
