using System.Security.Cryptography;
using System.Text;
using MComic.Application.Abstractions.Storage;
using MComic.Domain.ValueObjects;
using MComic.Reader.Exceptions;
using MComic.Reader.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MComic.Reader.Caching;

/// <summary>
/// File-system implementation of <see cref="IReaderPageCache"/> storing disposable page payloads in
/// <c>{CacheDirectory}/Pages/</c> and coordinating active leases with <see cref="IStorageResourceLeaseTracker"/>.
/// </summary>
/// <param name="storagePaths">The platform-resolved application data and cache paths.</param>
/// <param name="leaseTracker">The active resource lease tracker shared with cache cleanup.</param>
/// <param name="options">The reader configuration options.</param>
/// <param name="logger">The logger used for cache diagnostics.</param>
public sealed class ReaderPageCache(
    IApplicationStoragePaths storagePaths,
    IStorageResourceLeaseTracker leaseTracker,
    IOptions<ReaderOptions> options,
    ILogger<ReaderPageCache> logger) : IReaderPageCache
{
    /// <inheritdoc />
    public Task<Stream?> TryOpenCachedPageAsync(
        ComicId comicId,
        string pageKey,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!options.Value.UseDiskPageCache)
        {
            return Task.FromResult<Stream?>(null);
        }

        var cachePath = ResolvePageCachePath(comicId, pageKey);
        if (!File.Exists(cachePath))
        {
            return Task.FromResult<Stream?>(null);
        }

        var lease = leaseTracker.Acquire(cachePath);
        try
        {
            var stream = new FileStream(
                cachePath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                GetBufferSize(),
                FileOptions.Asynchronous | FileOptions.RandomAccess);

            return Task.FromResult<Stream?>(new TrackedReaderStream(stream, lease));
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException or IOException)
        {
            lease.Dispose();
            return Task.FromResult<Stream?>(null);
        }
        catch
        {
            lease.Dispose();
            throw;
        }
    }

    /// <inheritdoc />
    public async Task<Stream> StoreAndOpenPageAsync(
        ComicId comicId,
        string pageKey,
        Stream sourceStream,
        long maxBytes,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sourceStream);
        cancellationToken.ThrowIfCancellationRequested();

        if (!options.Value.UseDiskPageCache)
        {
            return await CopyToBoundedMemoryStreamAsync(sourceStream, maxBytes, cancellationToken)
                .ConfigureAwait(false);
        }

        var cachePath = ResolvePageCachePath(comicId, pageKey);
        var cacheDirectory = Path.GetDirectoryName(cachePath)!;
        Directory.CreateDirectory(cacheDirectory);

        var tempPath = Path.Combine(
            cacheDirectory,
            $"{Path.GetFileNameWithoutExtension(cachePath)}.{Guid.NewGuid():N}.tmp");

        using var tempLease = leaseTracker.Acquire(tempPath);
        var targetLease = leaseTracker.Acquire(cachePath);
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
                await CopyBoundedAsync(sourceStream, destination, maxBytes, bufferSize, cancellationToken)
                    .ConfigureAwait(false);
                await destination.FlushAsync(cancellationToken).ConfigureAwait(false);
            }

            try
            {
                File.Move(tempPath, cachePath, overwrite: true);
            }
            catch (IOException) when (File.Exists(cachePath))
            {
                // Another concurrent reader already populated this immutable cache entry.
                TryDeleteFile(tempPath);
            }

            var readStream = new FileStream(
                cachePath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                bufferSize,
                FileOptions.Asynchronous | FileOptions.RandomAccess);

            leaseTransferred = true;
            return new TrackedReaderStream(readStream, targetLease);
        }
        catch
        {
            TryDeleteFile(tempPath);
            if (!leaseTransferred)
            {
                targetLease.Dispose();
            }

            throw;
        }
    }

    /// <summary>
    /// Computes the deterministic, traversal-safe path inside <c>{CacheDirectory}/Pages/</c> for a comic page.
    /// </summary>
    /// <param name="comicId">The comic book identifier.</param>
    /// <param name="pageKey">The page resource key.</param>
    /// <returns>The validated absolute cache file path.</returns>
    private string ResolvePageCachePath(ComicId comicId, string pageKey)
    {
        var pagesRoot = Path.GetFullPath(Path.Combine(storagePaths.CacheDirectory, "Pages"));
        var comicHash = ComputeHash(comicId.Value);
        var pageHash = ComputeHash(pageKey);
        var candidate = Path.GetFullPath(Path.Combine(pagesRoot, comicHash, $"{pageHash}.page"));

        var normalizedRoot = pagesRoot.EndsWith(Path.DirectorySeparatorChar)
            ? pagesRoot
            : pagesRoot + Path.DirectorySeparatorChar;

        var comparison = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;

        if (!candidate.StartsWith(normalizedRoot, comparison))
        {
            throw new ReaderException("Resolved page cache path escapes the allowed cache directory.");
        }

        return candidate;
    }

    /// <summary>
    /// Copies bytes from <paramref name="source"/> into an in-memory stream while enforcing <paramref name="maxBytes"/>.
    /// </summary>
    /// <param name="source">The readable source stream.</param>
    /// <param name="maxBytes">The maximum permitted byte count.</param>
    /// <param name="cancellationToken">The token used to cancel the copy.</param>
    /// <returns>A seekable <see cref="MemoryStream"/> positioned at byte 0.</returns>
    private async Task<Stream> CopyToBoundedMemoryStreamAsync(
        Stream source,
        long maxBytes,
        CancellationToken cancellationToken)
    {
        var memory = new MemoryStream();
        try
        {
            await CopyBoundedAsync(source, memory, maxBytes, GetBufferSize(), cancellationToken)
                .ConfigureAwait(false);
            memory.Position = 0;
            return memory;
        }
        catch
        {
            await memory.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>
    /// Copies from <paramref name="source"/> to <paramref name="destination"/> while rejecting payloads exceeding <paramref name="maxBytes"/>.
    /// </summary>
    /// <param name="source">The readable source stream.</param>
    /// <param name="destination">The writable destination stream.</param>
    /// <param name="maxBytes">The maximum permitted byte count.</param>
    /// <param name="bufferSize">The copy buffer size in bytes.</param>
    /// <param name="cancellationToken">The token used to cancel the copy.</param>
    private static async Task CopyBoundedAsync(
        Stream source,
        Stream destination,
        long maxBytes,
        int bufferSize,
        CancellationToken cancellationToken)
    {
        var buffer = new byte[bufferSize];
        long totalRead = 0;

        while (true)
        {
            var bytesRead = await source.ReadAsync(buffer.AsMemory(), cancellationToken).ConfigureAwait(false);
            if (bytesRead == 0)
            {
                break;
            }

            totalRead += bytesRead;
            if (totalRead > maxBytes)
            {
                throw new CorruptArchiveException(
                    $"Page payload exceeded the configured maximum uncompressed size of {maxBytes} bytes.");
            }

            await destination.WriteAsync(buffer.AsMemory(0, bytesRead), cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Computes a lowercase SHA-256 hex digest for deterministic, path-safe cache file naming.
    /// </summary>
    /// <param name="input">The input string to hash.</param>
    /// <returns>A 64-character lowercase hexadecimal string.</returns>
    private static string ComputeHash(string input)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexStringLower(bytes);
    }

    /// <summary>
    /// Returns the clamped copy buffer size configured in <see cref="ReaderOptions"/>.
    /// </summary>
    /// <returns>A safe buffer size in bytes.</returns>
    private int GetBufferSize() => Math.Clamp(options.Value.StreamCopyBufferSize, 1024, 4 * 1024 * 1024);

    /// <summary>
    /// Best-effort deletion of a temporary cache staging file without masking an active exception.
    /// </summary>
    /// <param name="path">The temporary file path to delete.</param>
    private void TryDeleteFile(string path)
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
            logger.LogWarning(ex, "Could not delete temporary reader cache file at {FilePath}", path);
        }
    }
}
