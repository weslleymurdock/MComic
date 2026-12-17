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
/// local CBZ files, local image folders, provider-backed image folders, and downloaded <c>.mcomic</c> packages.
/// </summary>
/// <param name="localStorage">The offline local comic storage abstraction.</param>
/// <param name="providerRegistry">The content and storage provider registry.</param>
/// <param name="storagePaths">The platform-resolved application data and cache paths.</param>
/// <param name="leaseTracker">The active resource lease tracker.</param>
/// <param name="naturalComparer">The deterministic natural page order comparer.</param>
/// <param name="imageInspector">The image header and extension inspector.</param>
/// <param name="pageCache">The disposable page cache.</param>
/// <param name="options">The reader configuration options.</param>
public sealed class ComicContentSourceFactory(
    ILocalComicStorage localStorage,
    IComicProviderRegistry providerRegistry,
    IApplicationStoragePaths storagePaths,
    IStorageResourceLeaseTracker leaseTracker,
    INaturalPageOrderComparer naturalComparer,
    IImageMetadataInspector imageInspector,
    IReaderPageCache pageCache,
    IOptions<ReaderOptions> options) : IComicContentSourceFactory
{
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

        // Remote CBZ: stream once into a disposable seekable cache file tracked by active lease so
        // ZipArchive can inspect entries without buffering the entire archive in memory.
        return await OpenRemoteCbzAsync(comic, cancellationToken).ConfigureAwait(false);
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

        cancellationToken.ThrowIfCancellationRequested();

        var fullPath = Path.GetFullPath(filePath.Trim());
        if (!File.Exists(fullPath))
        {
            throw new NotFoundException("ComicArchive", fullPath);
        }

        var resolvedComicId = comicId ?? DeriveLocalComicId("cbz", fullPath);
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

            var source = CbzArchiveContentSource.Open(
                resolvedComicId,
                resolvedTitle,
                ComicFormat.Cbz,
                trackedStream,
                naturalComparer,
                imageInspector,
                pageCache,
                options.Value,
                cancellationToken);

            return Task.FromResult<IComicContentSource>(source);
        }
        catch
        {
            if (trackedStream is not null)
            {
                trackedStream.Dispose();
            }
            else
            {
                lease.Dispose();
            }

            throw;
        }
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
    /// Opens a comic that has already been downloaded into Stage 3 <see cref="ILocalComicStorage"/>,
    /// supporting both <see cref="ComicFormat.Cbz"/> and downloaded <see cref="ComicFormat.ImageFolder"/> (<c>.mcomic</c>) packages.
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
            if (comic.Format == ComicFormat.Cbz)
            {
                return CbzArchiveContentSource.Open(
                    comic.Id,
                    comic.Title,
                    ComicFormat.Cbz,
                    localStream,
                    naturalComparer,
                    imageInspector,
                    pageCache,
                    options.Value,
                    cancellationToken);
            }

            if (comic.Format == ComicFormat.ImageFolder)
            {
                // Stage 3 stores downloaded ImageFolder content as a single .mcomic package file.
                // Validate that the .mcomic container is a readable ZIP package.
                if (!await HasZipSignatureAsync(localStream, cancellationToken).ConfigureAwait(false))
                {
                    throw new CorruptArchiveException(
                        $"Downloaded ImageFolder package (.mcomic) for '{comic.Title}' is not a valid ZIP-based package.");
                }

                return CbzArchiveContentSource.Open(
                    comic.Id,
                    comic.Title,
                    ComicFormat.ImageFolder,
                    localStream,
                    naturalComparer,
                    imageInspector,
                    pageCache,
                    options.Value,
                    cancellationToken);
            }

            throw new UnsupportedComicFormatException(comic.Format);
        }
        catch
        {
            await localStream.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>
    /// Opens a remote CBZ comic by streaming it into a lease-tracked disposable cache file under <c>Cache/Pages/</c>
    /// so <see cref="System.IO.Compression.ZipArchive"/> can read entries on demand without buffering the whole archive in RAM.
    /// </summary>
    /// <param name="comic">The comic book entity.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>An initialized <see cref="IComicContentSource"/>.</returns>
    private async Task<IComicContentSource> OpenRemoteCbzAsync(
        ComicBook comic,
        CancellationToken cancellationToken)
    {
        var cacheRoot = Path.GetFullPath(Path.Combine(storagePaths.CacheDirectory, "Pages"));
        Directory.CreateDirectory(cacheRoot);

        var comicHash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(comic.Id.Value)));
        var cachedArchivePath = Path.Combine(cacheRoot, $"{comicHash}.archive.cbz");

        // Reuse an already-cached remote archive when present and valid to prevent redundant network downloads.
        if (options.Value.UseDiskPageCache && File.Exists(cachedArchivePath))
        {
            var cachedSource = await TryOpenCachedRemoteCbzAsync(comic, cachedArchivePath, cancellationToken)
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

            return CbzArchiveContentSource.Open(
                comic.Id,
                comic.Title,
                ComicFormat.Cbz,
                trackedArchiveStream,
                naturalComparer,
                imageInspector,
                pageCache,
                options.Value,
                cancellationToken);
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
    /// Attempts to open a previously cached remote CBZ archive under an active lease,
    /// discarding the cached file if it is unreadable or corrupted so the caller falls back to a fresh download.
    /// </summary>
    /// <param name="comic">The comic book entity.</param>
    /// <param name="cachedArchivePath">The absolute path of the cached CBZ archive.</param>
    /// <param name="cancellationToken">The token used to cancel opening.</param>
    /// <returns>An initialized <see cref="IComicContentSource"/> if the cached archive is valid; otherwise, <see langword="null"/>.</returns>
    private async Task<IComicContentSource?> TryOpenCachedRemoteCbzAsync(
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

            return CbzArchiveContentSource.Open(
                comic.Id,
                comic.Title,
                ComicFormat.Cbz,
                trackedArchiveStream,
                naturalComparer,
                imageInspector,
                pageCache,
                options.Value,
                cancellationToken);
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
    /// Validates that the comic format is supported by the Stage 4 reader engine.
    /// </summary>
    /// <param name="format">The comic format to check.</param>
    private static void EnsureReaderSupportedFormat(ComicFormat format)
    {
        if (format is not (ComicFormat.Cbz or ComicFormat.ImageFolder))
        {
            throw new UnsupportedComicFormatException(
                format,
                $"Comic format '{format}' is not supported by the reader engine. Supported formats are CBZ and ImageFolder.");
        }
    }

    /// <summary>
    /// Inspects the leading bytes of a seekable stream to determine whether it starts with a ZIP signature
    /// (local file header <c>PK\x03\x04</c> or empty archive end-of-central-directory <c>PK\x05\x06</c>).
    /// </summary>
    /// <param name="stream">The seekable stream to inspect.</param>
    /// <param name="cancellationToken">The token used to cancel the read.</param>
    /// <returns><see langword="true"/> if the stream starts with a valid ZIP signature; otherwise, <see langword="false"/>.</returns>
    private static async Task<bool> HasZipSignatureAsync(Stream stream, CancellationToken cancellationToken)
    {
        if (!stream.CanSeek)
        {
            return false;
        }

        var originalPosition = stream.Position;
        try
        {
            var header = new byte[4];
            var totalRead = 0;
            while (totalRead < header.Length)
            {
                var read = await stream.ReadAsync(header.AsMemory(totalRead), cancellationToken).ConfigureAwait(false);
                if (read == 0)
                {
                    return false;
                }

                totalRead += read;
            }

            return header[0] == 0x50 && header[1] == 0x4B &&
                   ((header[2] == 0x03 && header[3] == 0x04) || (header[2] == 0x05 && header[3] == 0x06));
        }
        finally
        {
            stream.Position = originalPosition;
        }
    }

    /// <summary>
    /// Derives a deterministic local <see cref="ComicId"/> for ad-hoc local file or directory reads.
    /// </summary>
    /// <param name="kind">The source kind prefix (<c>cbz</c> or <c>folder</c>).</param>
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
