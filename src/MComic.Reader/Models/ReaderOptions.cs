using MComic.Domain.Enums;

namespace MComic.Reader.Models;

/// <summary>
/// Configures safety limits, memory bounds, caching, prefetching, and progress persistence behavior
/// for the MComic reader engine.
/// </summary>
public sealed class ReaderOptions
{
    /// <summary>
    /// Gets or sets the maximum number of entries permitted inside a single CBZ archive.
    /// Default: <c>5,000</c> entries (accommodates large omnibuses while blocking archive-entry floods).
    /// </summary>
    public int MaxArchiveEntries { get; set; } = 5_000;

    /// <summary>
    /// Gets or sets the maximum uncompressed size in bytes permitted for a single page image entry.
    /// Default: <c>50 MiB</c> (<c>52,428,800</c> bytes) to allow high-resolution spreads while mitigating decompression bombs.
    /// </summary>
    public long MaxEntryUncompressedSizeBytes { get; set; } = 50L * 1024 * 1024;

    /// <summary>
    /// Gets or sets the maximum cumulative uncompressed size in bytes permitted across all image entries in an archive.
    /// Default: <c>2 GiB</c> (<c>2,147,483,648</c> bytes).
    /// </summary>
    public long MaxTotalUncompressedSizeBytes { get; set; } = 2L * 1024 * 1024 * 1024;

    /// <summary>
    /// Gets or sets the maximum number of upcoming pages to prefetch into the disposable page cache.
    /// Bounded between <c>0</c> (disabled) and <c>3</c>. Default: <c>1</c>.
    /// </summary>
    public int PrefetchAheadCount { get; set; } = 1;

    /// <summary>
    /// Gets or sets whether extracted or remote pages may be staged in the disposable <c>Cache/Pages/</c> directory
    /// with active lease protection. Default: <see langword="true"/>.
    /// </summary>
    public bool UseDiskPageCache { get; set; } = true;

    /// <summary>
    /// Gets or sets the streaming copy buffer size in bytes used when staging pages. Default: <c>81,920</c> bytes (80 KiB).
    /// </summary>
    public int StreamCopyBufferSize { get; set; } = 81_920;

    /// <summary>
    /// Gets or sets the minimum interval between non-terminal reading progress database writes during rapid navigation.
    /// Completion transitions, reading direction changes, explicit saves, and session closure always flush immediately.
    /// Default: <c>2</c> seconds.
    /// </summary>
    public TimeSpan ProgressPersistenceMinInterval { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Gets or sets the default reading direction applied when no prior reading progress exists.
    /// Default: <see cref="ReadingDirection.LeftToRight"/>.
    /// </summary>
    public ReadingDirection DefaultReadingDirection { get; set; } = ReadingDirection.LeftToRight;

    /// <summary>
    /// Gets or sets the default reading mode applied when opening a reader session.
    /// Default: <see cref="ReadingMode.SinglePage"/>.
    /// </summary>
    public ReadingMode DefaultReadingMode { get; set; } = ReadingMode.SinglePage;

    /// <summary>
    /// Gets or sets the rasterization DPI used when rendering PDF pages on demand.
    /// Clamped between <c>72</c> and <c>300</c> DPI to balance legibility and mobile memory usage. Default: <c>150</c>.
    /// </summary>
    public int PdfRenderDpi { get; set; } = 150;
}
