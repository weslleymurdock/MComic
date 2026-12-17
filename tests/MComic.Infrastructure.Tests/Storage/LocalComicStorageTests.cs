using System.Security.Cryptography;
using MComic.Application.Abstractions.Storage;
using MComic.Application.Exceptions;
using MComic.Domain.Enums;
using MComic.Domain.ValueObjects;
using MComic.Infrastructure.Persistence.Sqlite;
using MComic.Infrastructure.Storage;
using MComic.Infrastructure.Tests.TestHelpers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace MComic.Infrastructure.Tests.Storage;

/// <summary>
/// Verifies <see cref="LocalComicStorage"/> content persistence, retrieval, atomic replacement,
/// large-file streaming, cancellation, path-traversal protection, and I/O failure safety.
/// </summary>
public sealed class LocalComicStorageTests
{
    /// <summary>
    /// Fixed reference timestamp for deterministic storage tests.
    /// </summary>
    private static readonly DateTimeOffset BaseTime = new(2026, 7, 1, 10, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// Verifies saving, checking existence, retrieving descriptor, enumerating, reading, and deleting comic content.
    /// </summary>
    [Fact]
    public async Task SaveReadEnumerateDelete_FullLifecycleSucceeds()
    {
        using var scope = new TempStorageTestScope();
        var clock = new FakeDateTimeProvider(BaseTime);
        await using var provider = scope.BuildServiceProvider(clock);

        var storage = provider.GetRequiredService<ILocalComicStorage>();
        var ct = TestContext.Current.CancellationToken;
        var comicId = ComicId.Create("google-drive:abc123");
        var payload = "PK\x03\x04sample-cbz-content"u8.ToArray();
        var fileInfo = new ComicFileInfo("issue-01.cbz", ComicFormat.Cbz, payload.Length, "application/vnd.comicbook+zip");

        Assert.False(await storage.ExistsAsync(comicId, ct));
        Assert.Null(await storage.GetLocalContentAsync(comicId, ct));
        Assert.Empty(await storage.GetAllLocalContentAsync(ct));

        await using (var input = new MemoryStream(payload))
        {
            var saved = await storage.SaveContentAsync(comicId, fileInfo, input, ct);
            Assert.Equal(comicId, saved.ComicId);
            Assert.StartsWith("Library/Comics/", saved.RelativePath, StringComparison.Ordinal);
            Assert.EndsWith(".cbz", saved.RelativePath, StringComparison.Ordinal);
            Assert.Equal(payload.Length, saved.FileInfo.FileSizeBytes);
            Assert.Equal(BaseTime, saved.StoredAt);
        }

        Assert.True(await storage.ExistsAsync(comicId, ct));

        var descriptor = await storage.GetLocalContentAsync(comicId, ct);
        Assert.NotNull(descriptor);
        Assert.Equal("issue-01.cbz", descriptor.FileInfo.FileName);

        var all = await storage.GetAllLocalContentAsync(ct);
        Assert.Single(all);
        Assert.Equal(comicId, all[0].ComicId);

        await using (var readStream = await storage.OpenLocalReadAsync(comicId, ct))
        using (var copy = new MemoryStream())
        {
            await readStream.CopyToAsync(copy, ct);
            Assert.Equal(payload, copy.ToArray());
        }

        await storage.DeleteAsync(comicId, ct);
        Assert.False(await storage.ExistsAsync(comicId, ct));
        Assert.Null(await storage.GetLocalContentAsync(comicId, ct));
        await Assert.ThrowsAsync<NotFoundException>(() => storage.OpenLocalReadAsync(comicId, ct));

        // Deleting an already-deleted comic must be idempotent.
        await storage.DeleteAsync(comicId, ct);
    }

    /// <summary>
    /// Verifies multi-megabyte streaming persistence without buffering the full payload in memory.
    /// </summary>
    [Fact]
    public async Task SaveContentAsync_LargeFileStreaming_PersistsByteForByte()
    {
        using var scope = new TempStorageTestScope();
        await using var provider = scope.BuildServiceProvider();

        var storage = provider.GetRequiredService<ILocalComicStorage>();
        var ct = TestContext.Current.CancellationToken;
        var comicId = ComicId.Create("large-comic-1");

        const int totalSize = 5 * 1024 * 1024; // 5 MiB
        var expectedHash = ComputePatternHash(totalSize);

        await using (var patternStream = new DeterministicPatternStream(totalSize))
        {
            var fileInfo = new ComicFileInfo("large-issue.cbz", ComicFormat.Cbz, totalSize);
            var saved = await storage.SaveContentAsync(comicId, fileInfo, patternStream, ct);
            Assert.Equal(totalSize, saved.FileInfo.FileSizeBytes);
        }

        await using var readStream = await storage.OpenLocalReadAsync(comicId, ct);
        var actualHash = await SHA256.HashDataAsync(readStream, ct);
        Assert.Equal(expectedHash, actualHash);
    }

    /// <summary>
    /// Verifies that cancelling a save cleans up temporary files and never exposes incomplete content.
    /// </summary>
    [Fact]
    public async Task SaveContentAsync_CancelledMidStream_CleansUpTempFileAndExposesNothing()
    {
        using var scope = new TempStorageTestScope();
        await using var provider = scope.BuildServiceProvider();

        var storage = provider.GetRequiredService<ILocalComicStorage>();
        var resolver = provider.GetRequiredService<IStorageDirectoryResolver>();
        var comicId = ComicId.Create("cancel-comic");

        using var cts = new CancellationTokenSource();
        await using var cancellingStream = new FaultingReadStream(
            totalBytesBeforeFault: 64 * 1024,
            onFault: () =>
            {
                cts.Cancel();
                cts.Token.ThrowIfCancellationRequested();
            });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            storage.SaveContentAsync(
                comicId,
                new ComicFileInfo("cancel.cbz", ComicFormat.Cbz, 128 * 1024),
                cancellingStream,
                cts.Token));

        Assert.False(await storage.ExistsAsync(comicId, TestContext.Current.CancellationToken));
        Assert.Empty(Directory.EnumerateFiles(resolver.TemporaryDirectory));
    }

    /// <summary>
    /// Verifies that atomic replacement updates content on success and preserves the previously
    /// completed file intact if the replacement stream fails with an I/O error.
    /// </summary>
    [Fact]
    public async Task SaveContentAsync_AtomicReplacementAndFailedReplacementPreservesExistingContent()
    {
        using var scope = new TempStorageTestScope();
        await using var provider = scope.BuildServiceProvider();

        var storage = provider.GetRequiredService<ILocalComicStorage>();
        var resolver = provider.GetRequiredService<IStorageDirectoryResolver>();
        var ct = TestContext.Current.CancellationToken;
        var comicId = ComicId.Create("atomic-comic");

        var originalBytes = "original-complete-comic-bytes"u8.ToArray();
        await using (var initialStream = new MemoryStream(originalBytes))
        {
            await storage.SaveContentAsync(
                comicId,
                new ComicFileInfo("issue.cbz", ComicFormat.Cbz, originalBytes.Length),
                initialStream,
                ct);
        }

        // Simulate I/O failure mid-replacement: existing content must remain untouched.
        await using (var failingStream = new FaultingReadStream(
            totalBytesBeforeFault: 16,
            onFault: () => throw new IOException("Simulated disk full / I/O error.")))
        {
            await Assert.ThrowsAsync<PersistenceException>(() =>
                storage.SaveContentAsync(
                    comicId,
                    new ComicFileInfo("issue.cbz", ComicFormat.Cbz, 1024),
                    failingStream,
                    ct));
        }

        Assert.True(await storage.ExistsAsync(comicId, ct));
        Assert.Empty(Directory.EnumerateFiles(resolver.TemporaryDirectory));
        await using (var readBack = await storage.OpenLocalReadAsync(comicId, ct))
        using (var ms = new MemoryStream())
        {
            await readBack.CopyToAsync(ms, ct);
            Assert.Equal(originalBytes, ms.ToArray());
        }

        // Now perform a valid atomic replacement.
        var replacementBytes = "replacement-complete-comic-bytes-v2"u8.ToArray();
        await using (var replacementStream = new MemoryStream(replacementBytes))
        {
            var replaced = await storage.SaveContentAsync(
                comicId,
                new ComicFileInfo("issue-v2.cbz", ComicFormat.Cbz, replacementBytes.Length),
                replacementStream,
                ct);
            Assert.Equal(replacementBytes.Length, replaced.FileInfo.FileSizeBytes);
        }

        await using (var readBackV2 = await storage.OpenLocalReadAsync(comicId, ct))
        using (var ms = new MemoryStream())
        {
            await readBackV2.CopyToAsync(ms, ct);
            Assert.Equal(replacementBytes, ms.ToArray());
        }
    }

    /// <summary>
    /// Verifies that path-traversal-like comic identifiers are safely isolated inside <c>Library/Comics/</c>,
    /// and that explicit directory escape checks reject unsafe paths.
    /// </summary>
    [Fact]
    public async Task PathTraversalProtection_IsolatesFilesAndRejectsUnsafePaths()
    {
        using var scope = new TempStorageTestScope();
        await using var provider = scope.BuildServiceProvider();

        var storage = provider.GetRequiredService<ILocalComicStorage>();
        var resolver = provider.GetRequiredService<IStorageDirectoryResolver>();
        var ct = TestContext.Current.CancellationToken;

        var suspiciousId = ComicId.Create("../../../../etc/passwd");
        var payload = "safe-bytes"u8.ToArray();
        await using (var stream = new MemoryStream(payload))
        {
            var saved = await storage.SaveContentAsync(
                suspiciousId,
                new ComicFileInfo("safe.cbz", ComicFormat.Cbz, payload.Length),
                stream,
                ct);

            var fullPath = Path.GetFullPath(Path.Combine(scope.AppDataDirectory, saved.RelativePath));
            Assert.StartsWith(Path.GetFullPath(resolver.ComicsDirectory), fullPath, StringComparison.OrdinalIgnoreCase);
            Assert.True(File.Exists(fullPath));
        }

        Assert.Throws<ValidationException>(() =>
            LocalComicStorage.EnsureWithinDirectory(
                resolver.ComicsDirectory,
                Path.Combine(resolver.ComicsDirectory, "..", "escape.cbz")));

        Assert.Throws<ValidationException>(() =>
            new StorageDirectoryResolver(
                scope,
                Options.Create(new SqlitePersistenceOptions { DatabaseFileName = "../evil.db" })));
    }

    /// <summary>
    /// Verifies validation of uninitialized identifiers, unreadable streams, and truncated writes.
    /// </summary>
    [Fact]
    public async Task Validation_RejectsInvalidIdentifiersStreamsAndTruncatedWrites()
    {
        using var scope = new TempStorageTestScope();
        await using var provider = scope.BuildServiceProvider();

        var storage = provider.GetRequiredService<ILocalComicStorage>();
        var ct = TestContext.Current.CancellationToken;

        await Assert.ThrowsAsync<ValidationException>(() => storage.ExistsAsync(default, ct));
        await Assert.ThrowsAsync<ValidationException>(() => storage.GetLocalContentAsync(default, ct));
        await Assert.ThrowsAsync<ValidationException>(() => storage.OpenLocalReadAsync(default, ct));
        await Assert.ThrowsAsync<ValidationException>(() => storage.DeleteAsync(default, ct));

        var closedStream = new MemoryStream();
        closedStream.Dispose();
        await Assert.ThrowsAsync<ValidationException>(() =>
            storage.SaveContentAsync(
                ComicId.Create("comic-1"),
                new ComicFileInfo("issue.cbz", ComicFormat.Cbz),
                closedStream,
                ct));

        // Truncated stream (10 bytes when 100 expected) must fail validation and leave no partial file.
        await using var shortStream = new MemoryStream(new byte[10]);
        await Assert.ThrowsAsync<PersistenceException>(() =>
            storage.SaveContentAsync(
                ComicId.Create("truncated-comic"),
                new ComicFileInfo("truncated.cbz", ComicFormat.Cbz, FileSizeBytes: 100),
                shortStream,
                ct));
        Assert.False(await storage.ExistsAsync(ComicId.Create("truncated-comic"), ct));
    }

    /// <summary>
    /// Computes the SHA-256 digest for the deterministic byte pattern produced by <see cref="DeterministicPatternStream"/>.
    /// </summary>
    /// <param name="length">The total stream length in bytes.</param>
    /// <returns>The SHA-256 hash bytes.</returns>
    private static byte[] ComputePatternHash(int length)
    {
        using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[8192];
        var offset = 0;
        while (offset < length)
        {
            var chunk = Math.Min(buffer.Length, length - offset);
            for (var i = 0; i < chunk; i++)
            {
                buffer[i] = (byte)((offset + i) % 251);
            }

            hasher.AppendData(buffer, 0, chunk);
            offset += chunk;
        }

        return hasher.GetHashAndReset();
    }

    /// <summary>
    /// Readable stream generating a deterministic repeating byte pattern without allocating the entire payload in memory.
    /// </summary>
    /// <param name="totalLength">The total number of bytes to emit.</param>
    private sealed class DeterministicPatternStream(int totalLength) : Stream
    {
        /// <summary>
        /// Tracks the current byte offset within the stream.
        /// </summary>
        private int _position;

        /// <inheritdoc />
        public override bool CanRead => true;

        /// <inheritdoc />
        public override bool CanSeek => false;

        /// <inheritdoc />
        public override bool CanWrite => false;

        /// <inheritdoc />
        public override long Length => totalLength;

        /// <inheritdoc />
        public override long Position
        {
            get => _position;
            set => throw new NotSupportedException();
        }

        /// <inheritdoc />
        public override void Flush()
        {
        }

        /// <inheritdoc />
        public override int Read(byte[] buffer, int offset, int count)
        {
            var remaining = totalLength - _position;
            if (remaining <= 0)
            {
                return 0;
            }

            var toRead = Math.Min(count, remaining);
            for (var i = 0; i < toRead; i++)
            {
                buffer[offset + i] = (byte)((_position + i) % 251);
            }

            _position += toRead;
            return toRead;
        }

        /// <inheritdoc />
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        /// <inheritdoc />
        public override void SetLength(long value) => throw new NotSupportedException();

        /// <inheritdoc />
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    /// <summary>
    /// Readable stream that emits a fixed number of bytes and then invokes a fault callback.
    /// </summary>
    /// <param name="totalBytesBeforeFault">The number of bytes to return before faulting.</param>
    /// <param name="onFault">The callback executed once the byte threshold is reached.</param>
    private sealed class FaultingReadStream(int totalBytesBeforeFault, Action onFault) : Stream
    {
        /// <summary>
        /// Tracks total bytes already emitted.
        /// </summary>
        private int _emitted;

        /// <inheritdoc />
        public override bool CanRead => true;

        /// <inheritdoc />
        public override bool CanSeek => false;

        /// <inheritdoc />
        public override bool CanWrite => false;

        /// <inheritdoc />
        public override long Length => throw new NotSupportedException();

        /// <inheritdoc />
        public override long Position
        {
            get => _emitted;
            set => throw new NotSupportedException();
        }

        /// <inheritdoc />
        public override void Flush()
        {
        }

        /// <inheritdoc />
        public override int Read(byte[] buffer, int offset, int count)
        {
            var remaining = totalBytesBeforeFault - _emitted;
            if (remaining <= 0)
            {
                onFault();
                return 0;
            }

            var toRead = Math.Min(count, remaining);
            Array.Fill(buffer, (byte)0x5A, offset, toRead);
            _emitted += toRead;
            return toRead;
        }

        /// <inheritdoc />
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        /// <inheritdoc />
        public override void SetLength(long value) => throw new NotSupportedException();

        /// <inheritdoc />
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
