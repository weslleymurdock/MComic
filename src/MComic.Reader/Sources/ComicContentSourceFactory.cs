using System.Security.Cryptography;
using System.Text;
using MComic.Application.Abstractions.Providers;
using MComic.Application.Abstractions.Storage;
using MComic.Application.Exceptions;
using MComic.Domain.Entities;
using MComic.Domain.Enums;
using MComic.Domain.ValueObjects;
using MComic.Reader.Caching;
using MComic.Reader.Exceptions;
using MComic.Reader.Imaging;
using MComic.Reader.Models;
using MComic.Reader.Ordering;
using Microsoft.Extensions.Options;

namespace MComic.Reader.Sources;

/// <summary>
/// Resolves and opens the appropriate <see cref="IComicContentSource"/> for library comics,
/// local CBZ/CBR/PDF files, local image folders, provider-backed image folders, and downloaded <c>.mcomic</c> packages
/// using binary format detection and registered <see cref="IComicFormatAdapter"/> implementations.
/// </summary>
/// <param name="localStorage">The offline local comic storage abstraction.</param>
/// <param name="providerRegistry">The content and storage provider registry.</param>
/// <param name="storagePaths">The platform-resolved application data and cache paths.</param>
/// <param name="leaseTracker">The active resource lease tracker.</param>
/// <param name="naturalComparer">The deterministic natural page order comparer.</param>
/// <param name="imageInspector">The image header and extension inspector.</param>
/// <param name="pageCache">The disposable page cache.</param>
/// <param name="options">The reader configuration options.</param>
/// <param name="formatDetector">Optional binary format signature detector.</param>
/// <param name="formatAdapters">Optional registered format adapters.</param>
public sealed class ComicContentSourceFactory(
    ILocalComicStorage localStorage,
    IComicProviderRegistry providerRegistry,
    IApplicationStoragePaths storagePaths,
    IStorageResourceLeaseTracker leaseTracker,
    INaturalPageOrderComparer naturalComparer,
    IImageMetadataInspector imageInspector,
    IReaderPageCache pageCache,
    IOptions<ReaderOptions> options,
    IComicFormatDetector? formatDetector = null,
    IEnumerable<IComicFormatAdapter>? formatAdapters = null) : IComicContentSourceFactory
{
    /// <summary>
    /// Holds the effective binary format detector.
    /// </summary>
    private readonly IComicFormatDetector _formatDetector = formatDetector ?? new ComicFormatDetector();

    /// <summary>
    /// Holds the ordered list of registered format adapters, falling back to built-in CBZ/CBR/PDF adapters when omitted.
    /// </summary>
    private readonly IReadOnlyList<IComicFormatAdapter> _formatAdapters = BuildAdapters(
        formatAdapters,
        naturalComparer,
        imageInspector,
        pageCache,
        options);

    /// <inheritdoc />
    public async Task<IComicContentSource> OpenForComicAsync(
        ComicBook comic,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(comic);
        cancellationToken.ThrowIfCancellationRequested();

        EnsureReaderSupportedFormat(comic.Format);

        var localContent = await localStorage.GetLocalContentAsync(comic.Id, cancellationToken)
            .ConfigureAwait(false);

        if (localContent is not null)
        {
            return await OpenLocalStoredComicAsync(comic, cancellationToken).ConfigureAwait(false);
        }

        if (comic.Format == ComicFormat.ImageFolder)
        {
            return ProviderImageFolderSource.Create(
                comic,
                naturalComparer,
                imageInspector,
                providerRegistry,
                pageCache,
                options.Value);
        }

        // Remote single-file comic (CBZ, CBR, PDF): stream once into a disposable seekable cache file
        // tracked by active lease so format adapters can inspect/render pages without buffering the full file in RAM.
        return await OpenRemoteSingleFileComicAsync(comic, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public Task<IComicContentSource> OpenLocalCbzAsync(
        string filePath,
        ComicId? comicId,
        string? title,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            throw new ValidationException("CBZ file path cannot be null, empty, or whitespace.");
        }

        return OpenLocalFileCoreAsync(filePath, ComicFormat.Cbz, "cbz", comicId, title, cancellationToken);
    }

    /// <inheritdoc />
    public Task<IComicContentSource> OpenLocalFileAsync(
        string filePath,
        ComicId? comicId,
        string? title,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            throw new ValidationException("Comic file path cannot be null, empty, or whitespace.");
        }

        var declaredFormat = ComicFormatResolver.FromFileExtension(filePath);
        var kind = declaredFormat switch
        {
            ComicFormat.Cbz => "cbz",
            ComicFormat.Cbr => "cbr",
            ComicFormat.Pdf => "pdf",
            _ => "file",
        };

        return OpenLocalFileCoreAsync(filePath, declaredFormat, kind, comicId, title, cancellationToken);
    }

    /// <inheritdoc />
    public Task<IComicContentSource> OpenLocalImageFolderAsync(
        string directoryPath,
        ComicId? comicId,
        string? title,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(directoryPath))
        {
            throw new ValidationException("Image folder directory path cannot be null, empty, or whitespace.");
        }

        cancellationToken.ThrowIfCancellationRequested();

        var fullPath = Path.GetFullPath(directoryPath.Trim());
        var resolvedComicId = comicId ?? DeriveLocalComicId("folder", fullPath);
        var resolvedTitle = string.IsNullOrWhiteSpace(title)
            ? new DirectoryInfo(fullPath).Name
            : title.Trim();

        var source = LocalDirectoryImageFolderSource.Open(
            fullPath,
            resolvedComicId,
            resolvedTitle,
            naturalComparer,
            imageInspector,
            leaseTracker,
            options.Value,
            cancellationToken);

        return Task.FromResult<IComicContentSource>(source);
    }

    /// <summary>
    /// Opens a local single-file comic under an active lease, detecting its container format via binary signature
    /// and delegating to the matching <see cref="IComicFormatAdapter"/>.
    /// </summary>
    /// <param name="filePath">The local file path.</param>
    /// <param name="declaredFormat">The declared or extension-inferred format.</param>
    /// <param name="idKind">The deterministic local comic identifier prefix.</param>
    /// <param name="comicId">An optional explicit comic identifier.</param>
    /// <param name="title">An optional explicit title.</param>
    /// <param name="cancellationToken">The token used to cancel opening.</param>
    /// <returns>An initialized <see cref="IComicContentSource"/>.</returns>
    private async Task<IComicContentSource> OpenLocalFileCoreAsync(
        string filePath,
        ComicFormat declaredFormat,
        string idKind,
        ComicId? comicId,
        string? title,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var fullPath = Path.GetFullPath(filePath.Trim());
        if (!File.Exists(fullPath))
        {
            throw new NotFoundException("ComicArchive", fullPath);
        }

        var resolvedComicId = comicId ?? DeriveLocalComicId(idKind, fullPath);
        var resolvedTitle = string.IsNullOrWhiteSpace(title)
            ? Path.GetFileNameWithoutExtension(fullPath)
            : title.Trim();

        var lease = leaseTracker.Acquire(fullPath);
        Stream? trackedStream = null;
        try
        {
            var fileStream = new FileStream(
                fullPath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                GetBufferSize(),
                FileOptions.Asynchronous | FileOptions.RandomAccess);

            trackedStream = new TrackedReaderStream(fileStream, lease);

            return await OpenStreamWithAdapterAsync(
                    resolvedComicId,
                    resolvedTitle,
                    declaredFormat,
                    logicalFormatOverride: null,
                    trackedStream,
                    cancellationToken)
                .ConfigureAwait(false);
        }
        catch
        {
            if (trackedStream is not null)
            {
                await trackedStream.DisposeAsync().ConfigureAwait(false);
            }
            else
            {
                lease.Dispose();
            }

            throw;
        }
    }

    /// <summary>
    /// Opens a comic that has already been downloaded into Stage 3 <see cref="ILocalComicStorage"/>,
    /// supporting CBZ, CBR, PDF, and downloaded <see cref="ComicFormat.ImageFolder"/> (<c>.mcomic</c>) packages.
    /// </summary>
    /// <param name="comic">The comic book entity.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>An initialized <see cref="IComicContentSource"/>.</returns>
    private async Task<IComicContentSource> OpenLocalStoredComicAsync(
        ComicBook comic,
        CancellationToken cancellationToken)
    {
        var localStream = await localStorage.OpenLocalReadAsync(comic.Id, cancellationToken)
            .ConfigureAwait(false);

        try
        {
            if (comic.Format == ComicFormat.ImageFolder)
            {
                // Stage 3 stores downloaded ImageFolder content as a single .mcomic ZIP package.
                var detected = await _formatDetector.DetectAsync(localStream, ComicFormat.Cbz, cancellationToken)
                    .ConfigureAwait(false);
                if (detected != ComicFormat.Cbz)
                {
                    throw new CorruptArchiveException(
                        $"Downloaded ImageFolder package (.mcomic) for '{comic.Title}' is not a valid ZIP-based package.");
                }

                var zipAdapter = ResolveAdapter(ComicFormat.Cbz);
                return await zipAdapter.OpenAsync(
                        comic.Id,
                        comic.Title,
                        ComicFormat.ImageFolder,
                        localStream,
                        cancellationToken)
                    .ConfigureAwait(false);
            }

            return await OpenStreamWithAdapterAsync(
                    comic.Id,
                    comic.Title,
                    comic.Format,
                    logicalFormatOverride: null,
                    localStream,
                    cancellationToken)
                .ConfigureAwait(false);
        }
        catch
        {
            await localStream.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>
    /// Opens a remote single-file comic (CBZ, CBR, or PDF) by streaming it into a lease-tracked disposable cache file
    /// under <c>Cache/Pages/</c> so format adapters can read entries or render pages without buffering the full file in RAM.
    /// </summary>
    /// <param name="comic">The comic book entity.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>An initialized <see cref="IComicContentSource"/>.</returns>
    private async Task<IComicContentSource> OpenRemoteSingleFileComicAsync(
        ComicBook comic,
        CancellationToken cancellationToken)
    {
        var cacheRoot = Path.GetFullPath(Path.Combine(storagePaths.CacheDirectory, "Pages"));
        Directory.CreateDirectory(cacheRoot);

        var comicHash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(comic.Id.Value)));
        var cacheExtension = GetCacheFileExtension(comic.Format);
        var cachedArchivePath = Path.Combine(cacheRoot, $"{comicHash}.archive.{cacheExtension}");

        // Reuse an already-cached remote file when present and valid to prevent redundant network downloads.
        if (options.Value.UseDiskPageCache && File.Exists(cachedArchivePath))
        {
            var cachedSource = await TryOpenCachedRemoteFileAsync(comic, cachedArchivePath, cancellationToken)
                .ConfigureAwait(false);
            if (cachedSource is not null)
            {
                return cachedSource;
            }
        }

        var storageProvider = providerRegistry.GetStorageProvider(comic.ContentReference.ProviderId);
        await using var remoteStream = await storageProvider.OpenReadAsync(comic.ContentReference, cancellationToken)
            .ConfigureAwait(false);

        var tempPath = Path.Combine(cacheRoot, $"{comicHash}.{Guid.NewGuid():N}.archive.tmp");

        using var tempLease = leaseTracker.Acquire(tempPath);
        var archiveLease = leaseTracker.Acquire(cachedArchivePath);
        Stream? trackedArchiveStream = null;
        var leaseTransferred = false;

        try
        {
            var bufferSize = GetBufferSize();
            await using (var destination = new FileStream(
                tempPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                bufferSize,
                FileOptions.Asynchronous | FileOptions.SequentialScan))
            {
                await remoteStream.CopyToAsync(destination, bufferSize, cancellationToken).ConfigureAwait(false);
                await destination.FlushAsync(cancellationToken).ConfigureAwait(false);
            }

            try
            {
                File.Move(tempPath, cachedArchivePath, overwrite: true);
            }
            catch (IOException) when (File.Exists(cachedArchivePath))
            {
                TryDeleteFile(tempPath);
            }

            var readStream = new FileStream(
                cachedArchivePath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                bufferSize,
                FileOptions.Asynchronous | FileOptions.RandomAccess);

            trackedArchiveStream = new TrackedReaderStream(readStream, archiveLease);
            leaseTransferred = true;

            return await OpenStreamWithAdapterAsync(
                    comic.Id,
                    comic.Title,
                    comic.Format,
                    logicalFormatOverride: null,
                    trackedArchiveStream,
                    cancellationToken)
                .ConfigureAwait(false);
        }
        catch
        {
            TryDeleteFile(tempPath);
            if (trackedArchiveStream is not null)
            {
                await trackedArchiveStream.DisposeAsync().ConfigureAwait(false);
            }
            else if (!leaseTransferred)
            {
                archiveLease.Dispose();
            }

            throw;
        }
    }

    /// <summary>
    /// Attempts to open a previously cached remote comic file under an active lease,
    /// discarding the cached file if it is unreadable or corrupted so the caller falls back to a fresh download.
    /// </summary>
    /// <param name="comic">The comic book entity.</param>
    /// <param name="cachedArchivePath">The absolute path of the cached comic file.</param>
    /// <param name="cancellationToken">The token used to cancel opening.</param>
    /// <returns>An initialized <see cref="IComicContentSource"/> if the cached file is valid; otherwise, <see langword="null"/>.</returns>
    private async Task<IComicContentSource?> TryOpenCachedRemoteFileAsync(
        ComicBook comic,
        string cachedArchivePath,
        CancellationToken cancellationToken)
    {
        var archiveLease = leaseTracker.Acquire(cachedArchivePath);
        Stream? trackedArchiveStream = null;
        try
        {
            var fileInfo = new FileInfo(cachedArchivePath);
            if (!fileInfo.Exists || fileInfo.Length == 0)
            {
                archiveLease.Dispose();
                TryDeleteFile(cachedArchivePath);
                return null;
            }

            var readStream = new FileStream(
                cachedArchivePath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                GetBufferSize(),
                FileOptions.Asynchronous | FileOptions.RandomAccess);

            trackedArchiveStream = new TrackedReaderStream(readStream, archiveLease);

            return await OpenStreamWithAdapterAsync(
                    comic.Id,
                    comic.Title,
                    comic.Format,
                    logicalFormatOverride: null,
                    trackedArchiveStream,
                    cancellationToken)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            if (trackedArchiveStream is not null)
            {
                await trackedArchiveStream.DisposeAsync().ConfigureAwait(false);
            }
            else
            {
                archiveLease.Dispose();
            }

            throw;
        }
        catch (Exception ex) when (ex is CorruptArchiveException or IOException or UnauthorizedAccessException)
        {
            if (trackedArchiveStream is not null)
            {
                await trackedArchiveStream.DisposeAsync().ConfigureAwait(false);
            }
            else
            {
                archiveLease.Dispose();
            }

            TryDeleteFile(cachedArchivePath);
            return null;
        }
    }

    /// <summary>
    /// Detects the stream's actual binary format via <see cref="IComicFormatDetector"/> and opens it through
    /// the matching registered <see cref="IComicFormatAdapter"/>.
    /// </summary>
    /// <param name="comicId">The comic book identifier.</param>
    /// <param name="title">The comic display title.</param>
    /// <param name="declaredFormat">The declared or extension-inferred format.</param>
    /// <param name="logicalFormatOverride">An optional logical format override.</param>
    /// <param name="stream">The seekable backing stream.</param>
    /// <param name="cancellationToken">The token used to cancel opening.</param>
    /// <returns>An initialized <see cref="IComicContentSource"/>.</returns>
    private async Task<IComicContentSource> OpenStreamWithAdapterAsync(
        ComicId comicId,
        string title,
        ComicFormat declaredFormat,
        ComicFormat? logicalFormatOverride,
        Stream stream,
        CancellationToken cancellationToken)
    {
        var detectedFormat = await _formatDetector.DetectAsync(stream, declaredFormat, cancellationToken)
            .ConfigureAwait(false);

        if (detectedFormat == ComicFormat.Unknown)
        {
            if (declaredFormat is ComicFormat.Cb7 or ComicFormat.Cbt)
            {
                throw new UnsupportedComicFormatException(
                    declaredFormat,
                    $"Comic format '{declaredFormat}' is not supported by the reader engine.");
            }

            if (declaredFormat is ComicFormat.Cbz or ComicFormat.Cbr or ComicFormat.Pdf)
            {
                throw new CorruptArchiveException(
                    $"The comic file for '{title}' does not contain a valid {declaredFormat} binary signature or is corrupted.");
            }

            throw new UnsupportedComicFormatException(
                ComicFormat.Unknown,
                $"The file for '{title}' does not match any supported comic format (CBZ, CBR, PDF).");
        }

        var adapter = ResolveAdapter(detectedFormat);
        var logicalFormat = logicalFormatOverride ?? detectedFormat;

        return await adapter.OpenAsync(
                comicId,
                title,
                logicalFormat,
                stream,
                cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Resolves a registered <see cref="IComicFormatAdapter"/> capable of opening the specified format.
    /// </summary>
    /// <param name="format">The binary-detected comic format.</param>
    /// <returns>The matching <see cref="IComicFormatAdapter"/>.</returns>
    /// <exception cref="UnsupportedComicFormatException">Thrown when no adapter supports <paramref name="format"/>.</exception>
    private IComicFormatAdapter ResolveAdapter(ComicFormat format)
    {
        foreach (var adapter in _formatAdapters)
        {
            if (adapter.CanOpen(format))
            {
                return adapter;
            }
        }

        throw new UnsupportedComicFormatException(
            format,
            $"No registered format adapter supports comic format '{format}'.");
    }

    /// <summary>
    /// Validates that the comic format is supported by the reader engine (either ImageFolder or a registered format adapter).
    /// </summary>
    /// <param name="format">The comic format to check.</param>
    private void EnsureReaderSupportedFormat(ComicFormat format)
    {
        if (format == ComicFormat.ImageFolder)
        {
            return;
        }

        if (_formatAdapters.Any(adapter => adapter.CanOpen(format)))
        {
            return;
        }

        throw new UnsupportedComicFormatException(
            format,
            $"Comic format '{format}' is not supported by the reader engine. Supported formats are CBZ, CBR, PDF, and ImageFolder.");
    }

    /// <summary>
    /// Returns the disposable cache file extension associated with a single-file comic format.
    /// </summary>
    /// <param name="format">The comic format.</param>
    /// <returns>The lowercase file extension without leading dot.</returns>
    private static string GetCacheFileExtension(ComicFormat format) => format switch
    {
        ComicFormat.Cbz => "cbz",
        ComicFormat.Cbr => "cbr",
        ComicFormat.Pdf => "pdf",
        _ => "comic",
    };

    /// <summary>
    /// Builds the effective read-only adapter list, defaulting to CBZ, CBR, and PDF adapters when none are supplied.
    /// </summary>
    /// <param name="injectedAdapters">The optionally injected format adapters.</param>
    /// <param name="naturalComparer">The natural page order comparer.</param>
    /// <param name="imageInspector">The image header inspector.</param>
    /// <param name="pageCache">The disposable page cache.</param>
    /// <param name="options">The reader options.</param>
    /// <returns>A read-only list of format adapters.</returns>
    private static IReadOnlyList<IComicFormatAdapter> BuildAdapters(
        IEnumerable<IComicFormatAdapter>? injectedAdapters,
        INaturalPageOrderComparer naturalComparer,
        IImageMetadataInspector imageInspector,
        IReaderPageCache pageCache,
        IOptions<ReaderOptions> options)
    {
        if (injectedAdapters is not null)
        {
            var list = injectedAdapters.Where(adapter => adapter is not null).ToList();
            if (list.Count > 0)
            {
                return list.AsReadOnly();
            }
        }

        return new IComicFormatAdapter[]
        {
            new CbzComicFormatAdapter(naturalComparer, imageInspector, pageCache, options),
            new CbrComicFormatAdapter(naturalComparer, imageInspector, pageCache, options),
            new PdfComicFormatAdapter(pageCache, options),
        };
    }

    /// <summary>
    /// Derives a deterministic local <see cref="ComicId"/> for ad-hoc local file or directory reads.
    /// </summary>
    /// <param name="kind">The source kind prefix (<c>cbz</c>, <c>cbr</c>, <c>pdf</c>, or <c>folder</c>).</param>
    /// <param name="fullPath">The canonical absolute path.</param>
    /// <returns>A deterministic <see cref="ComicId"/>.</returns>
    private static ComicId DeriveLocalComicId(string kind, string fullPath)
    {
        var normalized = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
            ? fullPath.ToLowerInvariant()
            : fullPath;
        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)));
        return ComicId.Create($"local-{kind}:{hash[..16]}");
    }

    /// <summary>
    /// Returns the clamped buffer size configured in <see cref="ReaderOptions"/>.
    /// </summary>
    /// <returns>A safe buffer size in bytes.</returns>
    private int GetBufferSize() => Math.Clamp(options.Value.StreamCopyBufferSize, 1024, 4 * 1024 * 1024);

    /// <summary>
    /// Best-effort deletion of a temporary staging file.
    /// </summary>
    /// <param name="path">The temporary file path to delete.</param>
    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Ignore cleanup failure for best-effort temporary file removal.
        }
    }
}
