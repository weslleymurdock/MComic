using MComic.Domain.Enums;
using MComic.Domain.ValueObjects;
using MComic.Reader.Caching;
using MComic.Reader.Exceptions;
using MComic.Reader.Imaging;
using MComic.Reader.Models;
using MComic.Reader.Ordering;
using SharpCompress.Archives.Rar;
using SharpCompress.Common;

namespace MComic.Reader.Sources;

/// <summary>
/// Implements <see cref="IComicContentSource"/> over a RAR-based comic archive (<c>.cbr</c>, RAR4 and RAR5)
/// using pure-managed <c>SharpCompress</c> without extracting the full archive upfront.
/// </summary>
/// <param name="comicId">The unique comic book identifier.</param>
/// <param name="title">The comic display title.</param>
/// <param name="format">The logical comic format.</param>
/// <param name="archiveStream">The seekable backing archive stream owned by this source.</param>
/// <param name="archive">The open read-only <see cref="RarArchive"/> owned by this source.</param>
/// <param name="pages">The deterministically ordered list of validated image page descriptors.</param>
/// <param name="entriesByIndex">The ordered RAR entries aligned with <paramref name="pages"/>.</param>
/// <param name="coverCandidate">The identified cover candidate, if any.</param>
/// <param name="pageCache">The disposable page cache used to stage extracted pages safely.</param>
/// <param name="maxEntryUncompressedSizeBytes">The maximum permitted uncompressed size per page entry.</param>
internal sealed class CbrArchiveContentSource(
    ComicId comicId,
    string title,
    ComicFormat format,
    Stream archiveStream,
    RarArchive archive,
    IReadOnlyList<ReaderPageInfo> pages,
    IReadOnlyList<RarArchiveEntry> entriesByIndex,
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
    /// Synchronizes access to the non-thread-safe <see cref="RarArchive"/> instance.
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
    /// Opens and inspects a RAR-based comic archive stream without extracting its entries.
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
    /// <returns>An initialized <see cref="CbrArchiveContentSource"/>.</returns>
    public static CbrArchiveContentSource Open(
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

        RarArchive? archive = null;
        try
        {
            archiveStream.Position = 0;
            var sharpOptions = new SharpCompress.Readers.ReaderOptions
            {
                LeaveStreamOpen = true,
            };
            archive = RarArchive.Open(archiveStream, sharpOptions);

            if (archive.IsEncrypted)
            {
                throw new CorruptArchiveException(
                    $"The CBR archive for '{title}' is encrypted or password-protected, which is not supported.");
            }

            var candidates = new List<DiscoveredRarEntry>();
            long totalUncompressedBytes = 0;
            var inspectedCount = 0;

            foreach (var entry in archive.Entries)
            {
                cancellationToken.ThrowIfCancellationRequested();

                inspectedCount++;
                if (inspectedCount > options.MaxArchiveEntries)
                {
                    throw new CorruptArchiveException(
                        $"Archive exceeds the maximum allowed entry limit of {options.MaxArchiveEntries}.");
                }

                if (entry.IsEncrypted)
                {
                    throw new CorruptArchiveException(
                        $"The CBR archive for '{title}' contains encrypted entries, which are not supported.");
                }

                var rawKey = entry.Key;
                if (string.IsNullOrEmpty(rawKey))
                {
                    if (entry.IsDirectory)
                    {
                        continue;
                    }

                    throw new CorruptArchiveException("Archive contains an entry with an empty path.");
                }

                var normalizedPath = CbzArchiveContentSource.ValidateAndNormalizeEntryPath(rawKey);
                if (entry.IsDirectory || string.IsNullOrEmpty(normalizedPath) || normalizedPath.EndsWith('/'))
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

                if (entry.Size < 0 || entry.Size > options.MaxEntryUncompressedSizeBytes)
                {
                    throw new CorruptArchiveException(
                        $"Archive entry '{normalizedPath}' declares an uncompressed size of {entry.Size} bytes, exceeding the maximum allowed limit of {options.MaxEntryUncompressedSizeBytes} bytes.");
                }

                totalUncompressedBytes += entry.Size;
                if (totalUncompressedBytes > options.MaxTotalUncompressedSizeBytes)
                {
                    throw new CorruptArchiveException(
                        $"Archive total uncompressed image size exceeds the maximum allowed limit of {options.MaxTotalUncompressedSizeBytes} bytes.");
                }

                candidates.Add(new DiscoveredRarEntry(
                    Entry: entry,
                    NormalizedPath: normalizedPath,
                    FileName: fileName,
                    Format: imageInspector.InferFormatFromExtension(fileName),
                    SizeBytes: entry.Size));
            }

            candidates.Sort((left, right) => naturalComparer.Compare(left.NormalizedPath, right.NormalizedPath));

            var coverIndex = SelectCoverCandidateIndex(candidates);
            var pages = new List<ReaderPageInfo>(candidates.Count);
            var orderedEntries = new List<RarArchiveEntry>(candidates.Count);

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
                orderedEntries.Add(item.Entry);
            }

            var coverCandidate = coverIndex >= 0 ? pages[coverIndex] : null;
            return new CbrArchiveContentSource(
                comicId,
                title,
                format,
                archiveStream,
                archive,
                pages.AsReadOnly(),
                orderedEntries.AsReadOnly(),
                coverCandidate,
                pageCache,
                options.MaxEntryUncompressedSizeBytes);
        }
        catch (CryptographicException ex)
        {
            archive?.Dispose();
            throw new CorruptArchiveException(
                $"The CBR archive for '{title}' is encrypted or password-protected, which is not supported.",
                ex);
        }
        catch (Exception ex) when (ex is ArchiveException or InvalidFormatException or InvalidDataException or IncompleteArchiveException or EndOfStreamException or InvalidOperationException)
        {
            archive?.Dispose();
            throw new CorruptArchiveException(
                $"The comic archive for '{title}' is corrupted or not a valid RAR/CBR file.",
                ex);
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

            cached = await pageCache.TryOpenCachedPageAsync(ComicId, page.ResourceKey, cancellationToken)
                .ConfigureAwait(false);
            if (cached is not null)
            {
                return cached;
            }

            var entry = entriesByIndex[pageIndex];
            try
            {
                await using var entryStream = entry.OpenEntryStream();
                return await pageCache.StoreAndOpenPageAsync(
                        ComicId,
                        page.ResourceKey,
                        entryStream,
                        maxEntryUncompressedSizeBytes,
                        cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (CryptographicException ex)
            {
                throw new CorruptArchiveException(
                    $"Archive entry '{page.ResourceKey}' is encrypted or password-protected, which is not supported.",
                    ex);
            }
            catch (Exception ex) when (ex is ArchiveException or InvalidFormatException or InvalidDataException or IncompleteArchiveException or EndOfStreamException or InvalidOperationException)
            {
                throw new CorruptArchiveException(
                    $"Failed to decompress CBR archive entry '{page.ResourceKey}'.",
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
    private static int SelectCoverCandidateIndex(IReadOnlyList<DiscoveredRarEntry> entries)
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
    /// Represents a validated image entry discovered during RAR archive inspection.
    /// </summary>
    /// <param name="Entry">The underlying RAR archive entry.</param>
    /// <param name="NormalizedPath">The forward-slash normalized relative path used for ordering and cache keys.</param>
    /// <param name="FileName">The leaf file name.</param>
    /// <param name="Format">The inferred image format.</param>
    /// <param name="SizeBytes">The declared uncompressed size in bytes.</param>
    private sealed record DiscoveredRarEntry(
        RarArchiveEntry Entry,
        string NormalizedPath,
        string FileName,
        ComicImageFormat Format,
        long SizeBytes);
}
