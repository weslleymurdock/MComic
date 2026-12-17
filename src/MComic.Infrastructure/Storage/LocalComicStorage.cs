using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MComic.Application.Abstractions.Common;
using MComic.Application.Abstractions.Storage;
using MComic.Application.Contracts;
using MComic.Application.Exceptions;
using MComic.Domain.Enums;
using MComic.Domain.ValueObjects;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MComic.Infrastructure.Storage;

/// <summary>
/// Implements <see cref="ILocalComicStorage"/> backed by platform-resolved application directories,
/// using deterministic collision-free file names, streaming I/O, atomic temporary-file promotion,
/// and active resource tracking.
/// </summary>
/// <param name="directoryResolver">The storage directory resolver.</param>
/// <param name="activeResourceTracker">The tracker marking active temp files and open streams.</param>
/// <param name="dateTimeProvider">The clock provider used for stored timestamps.</param>
/// <param name="options">The local storage configuration options.</param>
/// <param name="logger">The logger used for storage diagnostics.</param>
public sealed class LocalComicStorage(
    IStorageDirectoryResolver directoryResolver,
    IActiveStorageResourceTracker activeResourceTracker,
    IDateTimeProvider dateTimeProvider,
    IOptions<LocalStorageOptions> options,
    ILogger<LocalComicStorage> logger) : ILocalComicStorage
{
    /// <summary>
    /// File extension used for local comic metadata manifests stored alongside completed comic files.
    /// </summary>
    private const string ManifestExtension = ".meta.json";

    /// <summary>
    /// File extension used for staged temporary files in <c>Temporary/</c>.
    /// </summary>
    private const string TempExtension = ".tmp";

    /// <summary>
    /// Relative path prefix for permanent comic files stored under <c>Library/Comics/</c>.
    /// </summary>
    private const string ComicsRelativePrefix = "Library/Comics";

    /// <inheritdoc />
    public async Task<bool> ExistsAsync(ComicId comicId, CancellationToken cancellationToken)
    {
        ValidateComicId(comicId);
        cancellationToken.ThrowIfCancellationRequested();

        var content = await GetLocalContentAsync(comicId, cancellationToken).ConfigureAwait(false);
        return content is not null;
    }

    /// <inheritdoc />
    public async Task<LocalComicContent?> GetLocalContentAsync(ComicId comicId, CancellationToken cancellationToken)
    {
        ValidateComicId(comicId);
        cancellationToken.ThrowIfCancellationRequested();

        var storageKey = ComputeStorageKey(comicId);
        var manifestPath = GetManifestPath(storageKey);

        if (!File.Exists(manifestPath))
        {
            return null;
        }

        return await TryReadValidatedDescriptorAsync(manifestPath, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<LocalComicContent>> GetAllLocalContentAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var comicsDirectory = directoryResolver.ComicsDirectory;
        if (!Directory.Exists(comicsDirectory))
        {
            return Array.Empty<LocalComicContent>();
        }

        var descriptors = new List<LocalComicContent>();
        foreach (var manifestPath in Directory.EnumerateFiles(comicsDirectory, $"*{ManifestExtension}", SearchOption.TopDirectoryOnly))
        {
            cancellationToken.ThrowIfCancellationRequested();

            var descriptor = await TryReadValidatedDescriptorAsync(manifestPath, cancellationToken)
                .ConfigureAwait(false);
            if (descriptor is not null)
            {
                descriptors.Add(descriptor);
            }
        }

        descriptors.Sort(static (left, right) =>
            string.Compare(left.ComicId.Value, right.ComicId.Value, StringComparison.Ordinal));

        return descriptors.AsReadOnly();
    }

    /// <inheritdoc />
    public async Task<LocalComicContent> SaveContentAsync(
        ComicId comicId,
        ComicFileInfo fileInfo,
        Stream content,
        CancellationToken cancellationToken)
    {
        ValidateComicId(comicId);
        ArgumentNullException.ThrowIfNull(fileInfo);
        ArgumentNullException.ThrowIfNull(content);
        cancellationToken.ThrowIfCancellationRequested();

        if (!content.CanRead)
        {
            throw new ValidationException("Comic content stream must be readable.");
        }

        ComicFormatResolver.EnsureSupported(fileInfo.Format, nameof(fileInfo.Format));
        var fileExtension = ResolveSafeExtension(fileInfo);

        directoryResolver.EnsureDirectoryExists(directoryResolver.ComicsDirectory);
        directoryResolver.EnsureDirectoryExists(directoryResolver.TemporaryDirectory);

        var storageKey = ComputeStorageKey(comicId);
        CleanupAbandonedTempFilesForKey(storageKey);

        var operationId = Guid.NewGuid().ToString("N");
        var tempContentPath = Path.Combine(
            directoryResolver.TemporaryDirectory,
            $"{storageKey}.{operationId}.download{TempExtension}");
        var tempManifestPath = Path.Combine(
            directoryResolver.TemporaryDirectory,
            $"{storageKey}.{operationId}.meta{TempExtension}");

        var storedFileName = $"{storageKey}{fileExtension}";
        var finalContentPath = EnsureWithinDirectory(
            directoryResolver.ComicsDirectory,
            Path.Combine(directoryResolver.ComicsDirectory, storedFileName));
        var finalManifestPath = GetManifestPath(storageKey);
        var previousContentPath = await TryGetExistingBackingFilePathAsync(finalManifestPath, cancellationToken)
            .ConfigureAwait(false);

        var bufferSize = Math.Clamp(options.Value.CopyBufferSize, 1024, 4 * 1024 * 1024);

        using var tempContentLease = activeResourceTracker.Acquire(tempContentPath);
        using var tempManifestLease = activeResourceTracker.Acquire(tempManifestPath);

        try
        {
            long totalBytesWritten;
            await using (var destinationStream = new FileStream(
                tempContentPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                bufferSize,
                FileOptions.Asynchronous | FileOptions.SequentialScan))
            {
                totalBytesWritten = await CopyStreamAsync(content, destinationStream, bufferSize, cancellationToken)
                    .ConfigureAwait(false);

                await destinationStream.FlushAsync(cancellationToken).ConfigureAwait(false);
            }

            ValidateCompletedWrite(tempContentPath, totalBytesWritten, fileInfo);

            var storedAt = dateTimeProvider.UtcNow;
            var persistedFileInfo = new ComicFileInfo(
                fileInfo.FileName,
                fileInfo.Format,
                totalBytesWritten,
                fileInfo.ContentType,
                fileInfo.Checksum);

            var relativePath = $"{ComicsRelativePrefix}/{storedFileName}";
            var manifest = new LocalComicManifest(
                ComicId: comicId.Value,
                StoredFileName: storedFileName,
                RelativePath: relativePath,
                OriginalFileName: persistedFileInfo.FileName,
                Format: persistedFileInfo.Format,
                FileSizeBytes: persistedFileInfo.FileSizeBytes,
                ContentType: persistedFileInfo.ContentType,
                Checksum: persistedFileInfo.Checksum,
                StoredAt: storedAt);

            await using (var manifestStream = new FileStream(
                tempManifestPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                4096,
                FileOptions.Asynchronous))
            {
                await JsonSerializer.SerializeAsync(manifestStream, manifest, cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                await manifestStream.FlushAsync(cancellationToken).ConfigureAwait(false);
            }

            File.Move(tempContentPath, finalContentPath, overwrite: true);
            File.Move(tempManifestPath, finalManifestPath, overwrite: true);

            if (!string.IsNullOrWhiteSpace(previousContentPath) &&
                !string.Equals(previousContentPath, finalContentPath, GetPathComparison()) &&
                File.Exists(previousContentPath) &&
                !activeResourceTracker.IsActive(previousContentPath))
            {
                TryDeleteFile(previousContentPath);
            }

            return new LocalComicContent(comicId, relativePath, persistedFileInfo, storedAt);
        }
        catch (OperationCanceledException)
        {
            TryDeleteFile(tempContentPath);
            TryDeleteFile(tempManifestPath);
            throw;
        }
        catch (PersistenceException)
        {
            TryDeleteFile(tempContentPath);
            TryDeleteFile(tempManifestPath);
            throw;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            TryDeleteFile(tempContentPath);
            TryDeleteFile(tempManifestPath);
            throw new PersistenceException(
                $"Failed to persist local comic content for '{comicId.Value}'.",
                ex);
        }
        catch
        {
            TryDeleteFile(tempContentPath);
            TryDeleteFile(tempManifestPath);
            throw;
        }
    }

    /// <inheritdoc />
    public async Task<Stream> OpenLocalReadAsync(ComicId comicId, CancellationToken cancellationToken)
    {
        ValidateComicId(comicId);
        cancellationToken.ThrowIfCancellationRequested();

        var storageKey = ComputeStorageKey(comicId);
        var manifestPath = GetManifestPath(storageKey);
        var manifest = await TryReadManifestAsync(manifestPath, cancellationToken).ConfigureAwait(false);

        if (manifest is null)
        {
            throw new NotFoundException("LocalComicContent", comicId.Value);
        }

        var contentPath = EnsureWithinDirectory(
            directoryResolver.ComicsDirectory,
            Path.Combine(directoryResolver.ComicsDirectory, manifest.StoredFileName));

        if (!File.Exists(contentPath))
        {
            throw new NotFoundException("LocalComicContent", comicId.Value);
        }

        var lease = activeResourceTracker.Acquire(contentPath);
        try
        {
            var stream = new FileStream(
                contentPath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                Math.Clamp(options.Value.CopyBufferSize, 1024, 4 * 1024 * 1024),
                FileOptions.Asynchronous | FileOptions.RandomAccess);

            return new TrackedReadStream(stream, lease);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            lease.Dispose();
            throw new PersistenceException(
                $"Failed to open local comic content for '{comicId.Value}'.",
                ex);
        }
        catch
        {
            lease.Dispose();
            throw;
        }
    }

    /// <inheritdoc />
    public async Task DeleteAsync(ComicId comicId, CancellationToken cancellationToken)
    {
        ValidateComicId(comicId);
        cancellationToken.ThrowIfCancellationRequested();

        var storageKey = ComputeStorageKey(comicId);
        var manifestPath = GetManifestPath(storageKey);

        try
        {
            var existingContentPath = await TryGetExistingBackingFilePathAsync(manifestPath, cancellationToken)
                .ConfigureAwait(false);

            if (File.Exists(manifestPath))
            {
                File.Delete(manifestPath);
            }

            if (!string.IsNullOrWhiteSpace(existingContentPath) && File.Exists(existingContentPath))
            {
                File.Delete(existingContentPath);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new PersistenceException(
                $"Failed to delete local comic content for '{comicId.Value}'.",
                ex);
        }
    }

    /// <summary>
    /// Copies bytes asynchronously from <paramref name="source"/> to <paramref name="destination"/> without buffering the entire file.
    /// </summary>
    /// <param name="source">The readable source stream.</param>
    /// <param name="destination">The writable destination stream.</param>
    /// <param name="bufferSize">The chunk buffer size in bytes.</param>
    /// <param name="cancellationToken">The token used to cancel the copy.</param>
    /// <returns>The total number of bytes written.</returns>
    private static async Task<long> CopyStreamAsync(
        Stream source,
        Stream destination,
        int bufferSize,
        CancellationToken cancellationToken)
    {
        var buffer = new byte[bufferSize];
        long totalBytes = 0;

        while (true)
        {
            var bytesRead = await source.ReadAsync(buffer.AsMemory(), cancellationToken).ConfigureAwait(false);
            if (bytesRead == 0)
            {
                break;
            }

            await destination.WriteAsync(buffer.AsMemory(0, bytesRead), cancellationToken).ConfigureAwait(false);
            totalBytes += bytesRead;
        }

        return totalBytes;
    }

    /// <summary>
    /// Validates that the staged temporary file exists on disk and matches expected byte counts.
    /// </summary>
    /// <param name="tempFilePath">The staged temporary file path.</param>
    /// <param name="bytesWritten">The number of bytes written to disk.</param>
    /// <param name="fileInfo">The original comic file information.</param>
    /// <exception cref="PersistenceException">Thrown when the completed write is missing or truncated.</exception>
    private static void ValidateCompletedWrite(
        string tempFilePath,
        long bytesWritten,
        ComicFileInfo fileInfo)
    {
        var info = new FileInfo(tempFilePath);
        if (!info.Exists || info.Length != bytesWritten)
        {
            throw new PersistenceException(
                $"Staged download file validation failed for '{fileInfo.FileName}'.");
        }

        if (fileInfo.FileSizeBytes is > 0 && bytesWritten != fileInfo.FileSizeBytes.Value)
        {
            throw new PersistenceException(
                $"Downloaded content for '{fileInfo.FileName}' was incomplete: expected {fileInfo.FileSizeBytes.Value} bytes, wrote {bytesWritten} bytes.");
        }
    }

    /// <summary>
    /// Removes any abandoned, non-active temporary staging files belonging to the specified comic storage key.
    /// </summary>
    /// <param name="storageKey">The deterministic storage key for a comic book.</param>
    private void CleanupAbandonedTempFilesForKey(string storageKey)
    {
        var tempDirectory = directoryResolver.TemporaryDirectory;
        if (!Directory.Exists(tempDirectory))
        {
            return;
        }

        foreach (var candidate in Directory.EnumerateFiles(tempDirectory, $"{storageKey}.*{TempExtension}", SearchOption.TopDirectoryOnly))
        {
            if (activeResourceTracker.IsActive(candidate))
            {
                continue;
            }

            TryDeleteFile(candidate);
        }
    }

    /// <summary>
    /// Reads and validates a manifest file and verifies that its backing comic content file exists on disk.
    /// </summary>
    /// <param name="manifestPath">The absolute manifest file path.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A validated <see cref="LocalComicContent"/> descriptor, or <see langword="null"/> if incomplete or invalid.</returns>
    private async Task<LocalComicContent?> TryReadValidatedDescriptorAsync(
        string manifestPath,
        CancellationToken cancellationToken)
    {
        var manifest = await TryReadManifestAsync(manifestPath, cancellationToken).ConfigureAwait(false);
        if (manifest is null)
        {
            return null;
        }

        string backingFilePath;
        try
        {
            backingFilePath = EnsureWithinDirectory(
                directoryResolver.ComicsDirectory,
                Path.Combine(directoryResolver.ComicsDirectory, manifest.StoredFileName));
        }
        catch (ValidationException)
        {
            logger.LogWarning("Ignoring local comic manifest with unsafe stored file name: {ManifestPath}", manifestPath);
            return null;
        }

        if (!File.Exists(backingFilePath))
        {
            return null;
        }

        var comicId = ComicId.Create(manifest.ComicId);
        var fileInfo = new ComicFileInfo(
            manifest.OriginalFileName,
            manifest.Format,
            manifest.FileSizeBytes,
            manifest.ContentType,
            manifest.Checksum);

        return new LocalComicContent(comicId, manifest.RelativePath, fileInfo, manifest.StoredAt);
    }

    /// <summary>
    /// Attempts to resolve the existing backing comic file path referenced by a manifest, if present.
    /// </summary>
    /// <param name="manifestPath">The absolute manifest file path.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>The validated backing file path, or <see langword="null"/> if unavailable.</returns>
    private async Task<string?> TryGetExistingBackingFilePathAsync(
        string manifestPath,
        CancellationToken cancellationToken)
    {
        var manifest = await TryReadManifestAsync(manifestPath, cancellationToken).ConfigureAwait(false);
        if (manifest is null)
        {
            return null;
        }

        try
        {
            return EnsureWithinDirectory(
                directoryResolver.ComicsDirectory,
                Path.Combine(directoryResolver.ComicsDirectory, manifest.StoredFileName));
        }
        catch (ValidationException)
        {
            return null;
        }
    }

    /// <summary>
    /// Attempts to deserialize a local comic manifest file from disk.
    /// </summary>
    /// <param name="manifestPath">The absolute manifest file path.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>The deserialized manifest, or <see langword="null"/> if missing or malformed.</returns>
    private async Task<LocalComicManifest?> TryReadManifestAsync(
        string manifestPath,
        CancellationToken cancellationToken)
    {
        if (!File.Exists(manifestPath))
        {
            return null;
        }

        try
        {
            await using var stream = new FileStream(
                manifestPath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                4096,
                FileOptions.Asynchronous);

            var manifest = await JsonSerializer.DeserializeAsync<LocalComicManifest>(stream, cancellationToken: cancellationToken)
                .ConfigureAwait(false);

            if (manifest is null ||
                string.IsNullOrWhiteSpace(manifest.ComicId) ||
                string.IsNullOrWhiteSpace(manifest.StoredFileName) ||
                string.IsNullOrWhiteSpace(manifest.OriginalFileName))
            {
                return null;
            }

            return manifest;
        }
        catch (JsonException ex)
        {
            logger.LogWarning(ex, "Ignoring malformed local comic manifest at {ManifestPath}", manifestPath);
            return null;
        }
        catch (FileNotFoundException)
        {
            return null;
        }
    }

    /// <summary>
    /// Computes the deterministic, collision-free, path-safe storage key for a comic identifier.
    /// </summary>
    /// <param name="comicId">The comic book identifier.</param>
    /// <returns>A lowercase hexadecimal SHA-256 digest string.</returns>
    internal static string ComputeStorageKey(ComicId comicId)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(comicId.Value));
        return Convert.ToHexStringLower(hash);
    }

    /// <summary>
    /// Resolves the manifest file path for a deterministic storage key.
    /// </summary>
    /// <param name="storageKey">The deterministic comic storage key.</param>
    /// <returns>The validated absolute manifest file path.</returns>
    private string GetManifestPath(string storageKey)
    {
        return EnsureWithinDirectory(
            directoryResolver.ComicsDirectory,
            Path.Combine(directoryResolver.ComicsDirectory, $"{storageKey}{ManifestExtension}"));
    }

    /// <summary>
    /// Validates that a <see cref="ComicId"/> is initialized and non-empty.
    /// </summary>
    /// <param name="comicId">The comic identifier to validate.</param>
    /// <exception cref="ValidationException">Thrown when <paramref name="comicId"/> is uninitialized.</exception>
    private static void ValidateComicId(ComicId comicId)
    {
        if (string.IsNullOrWhiteSpace(comicId.Value))
        {
            throw new ValidationException("ComicId must be initialized.");
        }
    }

    /// <summary>
    /// Resolves a safe, canonical file extension for the specified <see cref="ComicFileInfo"/>.
    /// </summary>
    /// <param name="fileInfo">The comic file information.</param>
    /// <returns>A validated file extension starting with a period.</returns>
    private static string ResolveSafeExtension(ComicFileInfo fileInfo)
    {
        return fileInfo.Format switch
        {
            ComicFormat.Cbz => ".cbz",
            ComicFormat.Cbr => ".cbr",
            ComicFormat.Cb7 => ".cb7",
            ComicFormat.Cbt => ".cbt",
            ComicFormat.Pdf => ".pdf",
            ComicFormat.ImageFolder => ".mcomic",
            _ => throw new UnsupportedComicFormatException(fileInfo.Format),
        };
    }

    /// <summary>
    /// Verifies that a target file path resolves strictly inside the expected root directory,
    /// preventing path traversal escapes.
    /// </summary>
    /// <param name="rootDirectory">The allowed root directory.</param>
    /// <param name="candidatePath">The candidate file path to validate.</param>
    /// <returns>The normalized absolute file path.</returns>
    /// <exception cref="ValidationException">Thrown when <paramref name="candidatePath"/> escapes <paramref name="rootDirectory"/>.</exception>
    internal static string EnsureWithinDirectory(string rootDirectory, string candidatePath)
    {
        var normalizedRoot = Path.GetFullPath(rootDirectory);
        if (!normalizedRoot.EndsWith(Path.DirectorySeparatorChar))
        {
            normalizedRoot += Path.DirectorySeparatorChar;
        }

        var normalizedCandidate = Path.GetFullPath(candidatePath);
        if (!normalizedCandidate.StartsWith(normalizedRoot, GetPathComparison()))
        {
            throw new ValidationException(
                "Resolved storage path escapes the allowed storage directory.");
        }

        return normalizedCandidate;
    }

    /// <summary>
    /// Best-effort deletion of a temporary or superseded file without masking an active exception.
    /// </summary>
    /// <param name="path">The file path to delete.</param>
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
            logger.LogWarning(ex, "Could not delete temporary or superseded storage file at {FilePath}", path);
        }
    }

    /// <summary>
    /// Returns the appropriate path string comparison for the current operating system.
    /// </summary>
    /// <returns>Case-insensitive comparison on Windows/macOS and ordinal comparison on Linux.</returns>
    private static StringComparison GetPathComparison()
    {
        return OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;
    }

    /// <summary>
    /// Represents the serialized local comic metadata manifest persisted alongside a completed comic file.
    /// </summary>
    /// <param name="ComicId">The comic book identifier.</param>
    /// <param name="StoredFileName">The deterministic file name inside <c>Library/Comics/</c>.</param>
    /// <param name="RelativePath">The application-relative storage path.</param>
    /// <param name="OriginalFileName">The validated original comic file name.</param>
    /// <param name="Format">The comic format.</param>
    /// <param name="FileSizeBytes">The persisted file size in bytes.</param>
    /// <param name="ContentType">The optional MIME content type.</param>
    /// <param name="Checksum">The optional integrity checksum.</param>
    /// <param name="StoredAt">The UTC timestamp when the comic was stored locally.</param>
    private sealed record LocalComicManifest(
        string ComicId,
        string StoredFileName,
        string RelativePath,
        string OriginalFileName,
        ComicFormat Format,
        long? FileSizeBytes,
        string? ContentType,
        string? Checksum,
        DateTimeOffset StoredAt);

    /// <summary>
    /// Wraps a readable file stream so its active-resource lease is released when the stream is disposed.
    /// </summary>
    /// <param name="innerStream">The underlying file stream.</param>
    /// <param name="activeLease">The active resource lease to dispose alongside the stream.</param>
    private sealed class TrackedReadStream(Stream innerStream, IDisposable activeLease) : Stream
    {
        /// <summary>
        /// Tracks whether the lease has already been disposed.
        /// </summary>
        private int _disposed;

        /// <inheritdoc />
        public override bool CanRead => innerStream.CanRead;

        /// <inheritdoc />
        public override bool CanSeek => innerStream.CanSeek;

        /// <inheritdoc />
        public override bool CanWrite => false;

        /// <inheritdoc />
        public override long Length => innerStream.Length;

        /// <inheritdoc />
        public override long Position
        {
            get => innerStream.Position;
            set => innerStream.Position = value;
        }

        /// <inheritdoc />
        public override void Flush() => innerStream.Flush();

        /// <inheritdoc />
        public override int Read(byte[] buffer, int offset, int count) => innerStream.Read(buffer, offset, count);

        /// <inheritdoc />
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            => innerStream.ReadAsync(buffer, cancellationToken);

        /// <inheritdoc />
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            => innerStream.ReadAsync(buffer, offset, count, cancellationToken);

        /// <inheritdoc />
        public override long Seek(long offset, SeekOrigin origin) => innerStream.Seek(offset, origin);

        /// <inheritdoc />
        public override void SetLength(long value) => throw new NotSupportedException();

        /// <inheritdoc />
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        /// <inheritdoc />
        protected override void Dispose(bool disposing)
        {
            if (disposing && Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                try
                {
                    innerStream.Dispose();
                }
                finally
                {
                    activeLease.Dispose();
                }
            }

            base.Dispose(disposing);
        }

        /// <inheritdoc />
        public override async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                try
                {
                    await innerStream.DisposeAsync().ConfigureAwait(false);
                }
                finally
                {
                    activeLease.Dispose();
                }
            }

            await base.DisposeAsync().ConfigureAwait(false);
        }
    }
}
