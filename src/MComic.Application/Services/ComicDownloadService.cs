using MComic.Application.Abstractions.Persistence;
using MComic.Application.Abstractions.Providers;
using MComic.Application.Abstractions.Storage;
using MComic.Application.Contracts;
using MComic.Application.Exceptions;
using MComic.Domain.ValueObjects;

namespace MComic.Application.Services;

/// <summary>
/// Coordinates downloading comic books from provider-independent storage providers into local offline storage.
/// </summary>
/// <param name="libraryRepository">The library repository used to resolve comic book metadata and references.</param>
/// <param name="providerRegistry">The registry used to resolve the comic's storage provider.</param>
/// <param name="localStorage">The local storage abstraction where downloaded content is persisted.</param>
/// <param name="downloadCoordinator">Optional coordinator preventing duplicate concurrent downloads of the same comic.</param>
public sealed class ComicDownloadService(
    IComicLibraryRepository libraryRepository,
    IComicProviderRegistry providerRegistry,
    ILocalComicStorage localStorage,
    IDownloadExecutionCoordinator? downloadCoordinator = null) : IComicDownloadService
{
    /// <summary>
    /// Holds the effective download coordinator used to serialize concurrent downloads of the same comic book.
    /// </summary>
    private readonly IDownloadExecutionCoordinator _downloadCoordinator =
        downloadCoordinator ?? new DownloadExecutionCoordinator();

    /// <inheritdoc />
    public async Task<ComicDownloadResult> DownloadComicAsync(
        DownloadComicRequest request,
        IProgress<DownloadProgress>? progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();

        if (string.IsNullOrWhiteSpace(request.ComicId))
        {
            throw new ValidationException("ComicId cannot be null, empty, or whitespace.");
        }

        var comicId = ComicId.Create(request.ComicId);

        using var downloadLease = await _downloadCoordinator.AcquireAsync(comicId, cancellationToken)
            .ConfigureAwait(false);

        var comic = await libraryRepository.GetComicByIdAsync(comicId, cancellationToken)
            .ConfigureAwait(false);

        if (comic is null)
        {
            throw new NotFoundException("ComicBook", comicId.Value);
        }

        if (!ComicFormatResolver.IsSupported(comic.Format))
        {
            throw new UnsupportedComicFormatException(comic.Format);
        }

        if (!request.OverwriteExisting)
        {
            var existing = await localStorage.GetLocalContentAsync(comicId, cancellationToken)
                .ConfigureAwait(false);

            if (existing is not null)
            {
                return new ComicDownloadResult(comicId.Value, AlreadyDownloaded: true, existing);
            }
        }

        var storageProvider = providerRegistry.GetStorageProvider(comic.ContentReference.ProviderId);

        await using var sourceStream = await storageProvider.OpenReadAsync(
                comic.ContentReference,
                cancellationToken)
            .ConfigureAwait(false);

        await using Stream streamToSave = progress is null
            ? sourceStream
            : new ProgressReportingReadStream(sourceStream, comic.FileInfo.FileSizeBytes, progress);

        var storedContent = await localStorage.SaveContentAsync(
                comicId,
                comic.FileInfo,
                streamToSave,
                cancellationToken)
            .ConfigureAwait(false);

        return new ComicDownloadResult(comicId.Value, AlreadyDownloaded: false, storedContent);
    }

    /// <summary>
    /// Wraps a readable stream to report cumulative bytes read without buffering the full content in memory.
    /// </summary>
    /// <param name="innerStream">The underlying readable stream.</param>
    /// <param name="totalBytes">The optional total byte length expected.</param>
    /// <param name="progress">The progress sink to notify after each read.</param>
    private sealed class ProgressReportingReadStream(
        Stream innerStream,
        long? totalBytes,
        IProgress<DownloadProgress> progress) : Stream
    {
        /// <summary>
        /// Tracks total bytes read from the underlying stream.
        /// </summary>
        private long _bytesRead;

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
        public override int Read(byte[] buffer, int offset, int count)
        {
            var read = innerStream.Read(buffer, offset, count);
            ReportBytes(read);
            return read;
        }

        /// <inheritdoc />
        public override async ValueTask<int> ReadAsync(
            Memory<byte> buffer,
            CancellationToken cancellationToken = default)
        {
            var read = await innerStream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
            ReportBytes(read);
            return read;
        }

        /// <inheritdoc />
        public override async Task<int> ReadAsync(
            byte[] buffer,
            int offset,
            int count,
            CancellationToken cancellationToken)
        {
            var read = await innerStream.ReadAsync(buffer.AsMemory(offset, count), cancellationToken)
                .ConfigureAwait(false);
            ReportBytes(read);
            return read;
        }

        /// <inheritdoc />
        public override long Seek(long offset, SeekOrigin origin) => innerStream.Seek(offset, origin);

        /// <inheritdoc />
        public override void SetLength(long value) => throw new NotSupportedException();

        /// <inheritdoc />
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        /// <summary>
        /// Updates the byte counter and emits a <see cref="DownloadProgress"/> report when bytes were read.
        /// </summary>
        /// <param name="read">The number of bytes read in the most recent operation.</param>
        private void ReportBytes(int read)
        {
            if (read <= 0)
            {
                return;
            }

            _bytesRead += read;
            progress.Report(new DownloadProgress(_bytesRead, totalBytes));
        }
    }
}
