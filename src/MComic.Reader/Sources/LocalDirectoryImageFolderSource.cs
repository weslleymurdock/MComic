using MComic.Application.Abstractions.Storage;
using MComic.Application.Exceptions;
using MComic.Domain.Enums;
using MComic.Domain.ValueObjects;
using MComic.Reader.Caching;
using MComic.Reader.Exceptions;
using MComic.Reader.Imaging;
using MComic.Reader.Models;
using MComic.Reader.Ordering;

namespace MComic.Reader.Sources;

/// <summary>
/// Implements <see cref="IComicContentSource"/> over a local directory containing ordered comic page images,
/// opening individual image files on demand with active resource lease tracking.
/// </summary>
/// <param name="comicId">The unique comic book identifier.</param>
/// <param name="title">The comic display title.</param>
/// <param name="pages">The deterministically ordered list of discovered image pages.</param>
/// <param name="filePathsByIndex">The validated absolute file paths aligned with <paramref name="pages"/>.</param>
/// <param name="coverCandidate">The identified cover candidate, if any.</param>
/// <param name="leaseTracker">The active resource lease tracker protecting open files.</param>
/// <param name="bufferSize">The file stream buffer size in bytes.</param>
internal sealed class LocalDirectoryImageFolderSource(
    ComicId comicId,
    string title,
    IReadOnlyList<ReaderPageInfo> pages,
    IReadOnlyList<string> filePathsByIndex,
    ReaderPageInfo? coverCandidate,
    IStorageResourceLeaseTracker leaseTracker,
    int bufferSize) : IComicContentSource
{
    /// <summary>
    /// Operating-system metadata file names ignored during directory enumeration.
    /// </summary>
    private static readonly HashSet<string> IgnoredMetadataFileNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ".DS_Store",
        "Thumbs.db",
        "desktop.ini",
    };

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
    /// Enumerates supported image files in a local directory using deterministic natural ordering.
    /// </summary>
    /// <param name="directoryPath">The path to the local image directory.</param>
    /// <param name="comicId">The comic book identifier.</param>
    /// <param name="title">The comic display title.</param>
    /// <param name="naturalComparer">The deterministic natural page order comparer.</param>
    /// <param name="imageInspector">The image extension inspector.</param>
    /// <param name="leaseTracker">The active resource lease tracker.</param>
    /// <param name="options">The reader configuration options.</param>
    /// <param name="cancellationToken">The token used to cancel enumeration.</param>
    /// <returns>An initialized <see cref="LocalDirectoryImageFolderSource"/>.</returns>
    public static LocalDirectoryImageFolderSource Open(
        string directoryPath,
        ComicId comicId,
        string title,
        INaturalPageOrderComparer naturalComparer,
        IImageMetadataInspector imageInspector,
        IStorageResourceLeaseTracker leaseTracker,
        ReaderOptions options,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(directoryPath))
        {
            throw new ValidationException("Image folder directory path cannot be null, empty, or whitespace.");
        }

        cancellationToken.ThrowIfCancellationRequested();

        var fullDirectoryPath = Path.GetFullPath(directoryPath.Trim());
        if (!Directory.Exists(fullDirectoryPath))
        {
            throw new NotFoundException("ImageFolder", fullDirectoryPath);
        }

        var normalizedRoot = fullDirectoryPath.EndsWith(Path.DirectorySeparatorChar)
            ? fullDirectoryPath
            : fullDirectoryPath + Path.DirectorySeparatorChar;

        var pathComparison = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;

        var discovered = new List<(string RelativeKey, string FullPath, string FileName, ComicImageFormat Format, long SizeBytes)>();

        foreach (var filePath in Directory.EnumerateFiles(fullDirectoryPath, "*", SearchOption.AllDirectories))
        {
            cancellationToken.ThrowIfCancellationRequested();

            var fullFilePath = Path.GetFullPath(filePath);
            if (!fullFilePath.StartsWith(normalizedRoot, pathComparison))
            {
                continue;
            }

            var relativeKey = Path.GetRelativePath(fullDirectoryPath, fullFilePath).Replace('\\', '/');
            if (IsIgnoredSystemPath(relativeKey))
            {
                continue;
            }

            var fileName = Path.GetFileName(fullFilePath);
            if (!imageInspector.IsSupportedImageExtension(fileName))
            {
                continue;
            }

            var info = new FileInfo(fullFilePath);
            if (!info.Exists)
            {
                continue;
            }

            if (info.Length > options.MaxEntryUncompressedSizeBytes)
            {
                throw new ReaderException(
                    $"Image file '{relativeKey}' exceeds the maximum allowed page size of {options.MaxEntryUncompressedSizeBytes} bytes.");
            }

            discovered.Add((
                relativeKey,
                fullFilePath,
                fileName,
                imageInspector.InferFormatFromExtension(fileName),
                info.Length));
        }

        discovered.Sort((left, right) => naturalComparer.Compare(left.RelativeKey, right.RelativeKey));

        var coverIndex = SelectCoverIndex(discovered);
        var pages = new List<ReaderPageInfo>(discovered.Count);
        var filePaths = new List<string>(discovered.Count);

        for (var i = 0; i < discovered.Count; i++)
        {
            var item = discovered[i];
            pages.Add(new ReaderPageInfo(
                Index: i,
                ResourceKey: item.RelativeKey,
                FileName: item.FileName,
                Format: item.Format,
                Width: null,
                Height: null,
                SizeBytes: item.SizeBytes,
                IsCoverCandidate: i == coverIndex));
            filePaths.Add(item.FullPath);
        }

        var coverCandidate = coverIndex >= 0 ? pages[coverIndex] : null;
        var bufferSize = Math.Clamp(options.StreamCopyBufferSize, 1024, 4 * 1024 * 1024);

        return new LocalDirectoryImageFolderSource(
            comicId,
            title,
            pages.AsReadOnly(),
            filePaths.AsReadOnly(),
            coverCandidate,
            leaseTracker,
            bufferSize);
    }

    /// <inheritdoc />
    public Task<Stream> OpenPageStreamAsync(int pageIndex, CancellationToken cancellationToken)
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

        var filePath = filePathsByIndex[pageIndex];
        if (!File.Exists(filePath))
        {
            throw new NotFoundException("ComicPage", Pages[pageIndex].ResourceKey);
        }

        var lease = leaseTracker.Acquire(filePath);
        try
        {
            var stream = new FileStream(
                filePath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                bufferSize,
                FileOptions.Asynchronous | FileOptions.RandomAccess);

            return Task.FromResult<Stream>(new TrackedReaderStream(stream, lease));
        }
        catch (FileNotFoundException ex)
        {
            lease.Dispose();
            throw new NotFoundException("ComicPage", Pages[pageIndex].ResourceKey, ex);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            lease.Dispose();
            throw new ReaderException($"Failed to open local page image '{Pages[pageIndex].ResourceKey}'.", ex);
        }
        catch
        {
            lease.Dispose();
            throw;
        }
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        Interlocked.Exchange(ref _disposed, 1);
        return ValueTask.CompletedTask;
    }

    /// <summary>
    /// Determines whether a relative path belongs to ignored OS metadata.
    /// </summary>
    /// <param name="relativeKey">The forward-slash normalized relative path.</param>
    /// <returns><see langword="true"/> if ignored; otherwise, <see langword="false"/>.</returns>
    private static bool IsIgnoredSystemPath(string relativeKey)
    {
        var segments = relativeKey.Split('/', StringSplitOptions.RemoveEmptyEntries);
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
    /// Selects the cover candidate index from ordered discovered files.
    /// </summary>
    /// <param name="files">The ordered discovered file list.</param>
    /// <returns>The cover index, or <c>-1</c> if empty.</returns>
    private static int SelectCoverIndex(
        IReadOnlyList<(string RelativeKey, string FullPath, string FileName, ComicImageFormat Format, long SizeBytes)> files)
    {
        if (files.Count == 0)
        {
            return -1;
        }

        for (var i = 0; i < files.Count; i++)
        {
            var stem = Path.GetFileNameWithoutExtension(files[i].FileName);
            if (string.Equals(stem, "cover", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(stem, "folder", StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return 0;
    }
}
