using MComic.Application.Abstractions.Persistence;
using MComic.Application.Abstractions.Providers;
using MComic.Application.Abstractions.Storage;
using MComic.Application.Contracts;
using MComic.Application.Exceptions;
using MComic.Application.Services;
using MComic.Domain.Entities;
using MComic.Domain.Enums;
using MComic.Domain.ValueObjects;
using MComic.Infrastructure.Storage;
using MComic.Infrastructure.Tests.TestHelpers;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace MComic.Infrastructure.Tests.Downloads;

/// <summary>
/// Verifies end-to-end comic download orchestration, progress reporting, duplicate concurrent download
/// prevention, interruption recovery, and offline access across <see cref="ComicDownloadService"/>,
/// SQLite repositories, and <see cref="LocalComicStorage"/>.
/// </summary>
public sealed class ComicDownloadIntegrationTests
{
    /// <summary>
    /// Fixed reference timestamp for deterministic download tests.
    /// </summary>
    private static readonly DateTimeOffset BaseTime = new(2026, 8, 10, 9, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// Verifies successful download, cumulative progress reporting, existing content reuse,
    /// overwrite behavior, and offline library availability after reopening.
    /// </summary>
    [Fact]
    public async Task DownloadComicAsync_EndToEndSuccessProgressReuseAndOfflineRestart()
    {
        using var scope = new TempStorageTestScope();
        var ct = TestContext.Current.CancellationToken;
        var payloadV1 = Enumerable.Range(0, 200_000).Select(i => (byte)(i % 251)).ToArray();
        var payloadV2 = Enumerable.Range(0, 200_000).Select(i => (byte)((i + 7) % 251)).ToArray();

        var stubProvider = new StubStorageProvider("stub-cloud", _ => Task.FromResult<Stream>(new MemoryStream(payloadV1)));
        var comic = CreateComic("dl-comic-1", "stub-cloud", payloadV1.Length);

        await using (var provider1 = scope.BuildServiceProvider(configureServices: services =>
        {
            services.AddSingleton<IComicStorageProvider>(stubProvider);
        }))
        {
            var repo = provider1.GetRequiredService<IComicLibraryRepository>();
            var downloadService = provider1.GetRequiredService<IComicDownloadService>();
            var localLibrary = provider1.GetRequiredService<ILocalLibraryService>();

            await repo.SaveComicAsync(comic, ct);

            var reports = new List<DownloadProgress>();
            var result = await downloadService.DownloadComicAsync(
                new DownloadComicRequest(comic.Id.Value),
                new SynchronousProgress(reports.Add),
                ct);

            Assert.False(result.AlreadyDownloaded);
            Assert.Equal(1, stubProvider.OpenReadCalls);
            Assert.NotEmpty(reports);
            Assert.Equal(payloadV1.Length, reports[^1].BytesDownloaded);
            Assert.Equal(100.0, reports[^1].Percentage);
            Assert.True(await localLibrary.IsAvailableOfflineAsync(comic.Id.Value, ct));

            // Subsequent download without OverwriteExisting must reuse local content.
            var reused = await downloadService.DownloadComicAsync(
                new DownloadComicRequest(comic.Id.Value, OverwriteExisting: false),
                progress: null,
                ct);

            Assert.True(reused.AlreadyDownloaded);
            Assert.Equal(1, stubProvider.OpenReadCalls);

            // OverwriteExisting = true must re-download and replace content.
            stubProvider.StreamFactory = _ => Task.FromResult<Stream>(new MemoryStream(payloadV2));
            var overwritten = await downloadService.DownloadComicAsync(
                new DownloadComicRequest(comic.Id.Value, OverwriteExisting: true),
                progress: null,
                ct);

            Assert.False(overwritten.AlreadyDownloaded);
            Assert.Equal(2, stubProvider.OpenReadCalls);
        }

        // Reopen with a brand-new DI container and verify offline access without any network provider calls.
        await using (var provider2 = scope.BuildServiceProvider())
        {
            var localLibrary = provider2.GetRequiredService<ILocalLibraryService>();
            var localStorage = provider2.GetRequiredService<ILocalComicStorage>();

            Assert.True(await localLibrary.IsAvailableOfflineAsync(comic.Id.Value, ct));
            var descriptor = await localLibrary.GetLocalComicContentAsync(comic.Id.Value, ct);
            Assert.Equal(payloadV2.Length, descriptor.FileInfo.FileSizeBytes);

            await using var stream = await localStorage.OpenLocalReadAsync(comic.Id, ct);
            using var ms = new MemoryStream();
            await stream.CopyToAsync(ms, ct);
            Assert.Equal(payloadV2, ms.ToArray());
        }
    }

    /// <summary>
    /// Verifies that two concurrent downloads of the same comic execute the provider only once
    /// and the second caller safely receives the completed local content.
    /// </summary>
    [Fact]
    public async Task DownloadComicAsync_ConcurrentDuplicateRequests_PreventDuplicateProviderDownloads()
    {
        using var scope = new TempStorageTestScope();
        var ct = TestContext.Current.CancellationToken;
        var payload = new byte[32_768];
        Array.Fill(payload, (byte)0x33);

        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var enteredProvider = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var stubProvider = new StubStorageProvider("stub-cloud", async token =>
        {
            enteredProvider.TrySetResult();
            await gate.Task.WaitAsync(token);
            return new MemoryStream(payload);
        });

        await using var provider = scope.BuildServiceProvider(configureServices: services =>
        {
            services.AddSingleton<IComicStorageProvider>(stubProvider);
        });

        var repo = provider.GetRequiredService<IComicLibraryRepository>();
        var comic = CreateComic("concurrent-comic", "stub-cloud", payload.Length);
        await repo.SaveComicAsync(comic, ct);

        // Resolve two separate transient IComicDownloadService instances to simulate concurrent callers.
        var service1 = provider.GetRequiredService<IComicDownloadService>();
        var service2 = provider.GetRequiredService<IComicDownloadService>();

        var task1 = service1.DownloadComicAsync(new DownloadComicRequest(comic.Id.Value), null, ct);
        await enteredProvider.Task.WaitAsync(ct);

        var task2 = service2.DownloadComicAsync(new DownloadComicRequest(comic.Id.Value), null, ct);

        gate.SetResult();
        var results = await Task.WhenAll(task1, task2);

        Assert.Equal(1, stubProvider.OpenReadCalls);
        Assert.Equal(1, results.Count(r => !r.AlreadyDownloaded));
        Assert.Equal(1, results.Count(r => r.AlreadyDownloaded));
    }

    /// <summary>
    /// Verifies that an interrupted download cleans up temporary files, never exposes incomplete content,
    /// and that abandoned temporary files from a previous crash are safely recovered.
    /// </summary>
    [Fact]
    public async Task DownloadComicAsync_InterruptedDownloadAndAbandonedTempRecovery()
    {
        using var scope = new TempStorageTestScope();
        var ct = TestContext.Current.CancellationToken;
        var payload = "complete-recovery-payload"u8.ToArray();

        var stubProvider = new StubStorageProvider("stub-cloud", _ =>
            Task.FromResult<Stream>(new InterruptingStream(failAfterBytes: 8)));

        await using var provider = scope.BuildServiceProvider(configureServices: services =>
        {
            services.AddSingleton<IComicStorageProvider>(stubProvider);
        });

        var repo = provider.GetRequiredService<IComicLibraryRepository>();
        var downloadService = provider.GetRequiredService<IComicDownloadService>();
        var localLibrary = provider.GetRequiredService<ILocalLibraryService>();
        var resolver = provider.GetRequiredService<IStorageDirectoryResolver>();
        var cacheManager = provider.GetRequiredService<ICacheManagementService>();

        var comic = CreateComic("recover-comic", "stub-cloud", payload.Length);
        await repo.SaveComicAsync(comic, ct);

        // Pre-create an abandoned temporary file simulating a prior abrupt crash.
        resolver.EnsureDirectoryExists(resolver.TemporaryDirectory);
        var storageKey = LocalComicStorage.ComputeStorageKey(comic.Id);
        var abandonedTemp = Path.Combine(resolver.TemporaryDirectory, $"{storageKey}.abandoned.download.tmp");
        await File.WriteAllBytesAsync(abandonedTemp, "partial-crash-data"u8.ToArray(), ct);

        // Incomplete temp file must never be exposed as offline content.
        Assert.False(await localLibrary.IsAvailableOfflineAsync(comic.Id.Value, ct));

        // Interrupted download fails cleanly and cleans up both active and abandoned temp files for that comic.
        await Assert.ThrowsAsync<PersistenceException>(() =>
            downloadService.DownloadComicAsync(new DownloadComicRequest(comic.Id.Value), null, ct));

        Assert.False(await localLibrary.IsAvailableOfflineAsync(comic.Id.Value, ct));
        Assert.Empty(Directory.EnumerateFiles(resolver.TemporaryDirectory));

        // Also verify standalone abandoned temp cleanup works via ICacheManagementService.
        var orphanTemp = Path.Combine(resolver.TemporaryDirectory, "orphan-other.download.tmp");
        await File.WriteAllBytesAsync(orphanTemp, new byte[64], ct);
        var cleanup = await cacheManager.CleanupOrphanedTemporaryFilesAsync(ct);
        Assert.Equal(1, cleanup.FilesDeleted);
        Assert.Equal(64, cleanup.BytesFreed);

        // Retry with healthy stream succeeds.
        stubProvider.StreamFactory = _ => Task.FromResult<Stream>(new MemoryStream(payload));
        var recovered = await downloadService.DownloadComicAsync(new DownloadComicRequest(comic.Id.Value), null, ct);
        Assert.False(recovered.AlreadyDownloaded);
        Assert.True(await localLibrary.IsAvailableOfflineAsync(comic.Id.Value, ct));
    }

    /// <summary>
    /// Verifies that a failed replacement download (provider error or network interruption)
    /// preserves the previously completed offline comic intact.
    /// </summary>
    [Fact]
    public async Task DownloadComicAsync_FailedReplacementPreservesExistingOfflineContent()
    {
        using var scope = new TempStorageTestScope();
        var ct = TestContext.Current.CancellationToken;
        var originalPayload = "good-existing-comic-data"u8.ToArray();

        var stubProvider = new StubStorageProvider("stub-cloud", _ =>
            Task.FromResult<Stream>(new MemoryStream(originalPayload)));

        await using var provider = scope.BuildServiceProvider(configureServices: services =>
        {
            services.AddSingleton<IComicStorageProvider>(stubProvider);
        });

        var repo = provider.GetRequiredService<IComicLibraryRepository>();
        var downloadService = provider.GetRequiredService<IComicDownloadService>();
        var localStorage = provider.GetRequiredService<ILocalComicStorage>();

        var comic = CreateComic("preserve-comic", "stub-cloud", originalPayload.Length);
        await repo.SaveComicAsync(comic, ct);

        await downloadService.DownloadComicAsync(new DownloadComicRequest(comic.Id.Value), null, ct);

        // Now fail with ProviderAccessException during overwrite.
        stubProvider.StreamFactory = _ => throw new ProviderAccessException("stub-cloud", "Access denied.");
        await Assert.ThrowsAsync<ProviderAccessException>(() =>
            downloadService.DownloadComicAsync(new DownloadComicRequest(comic.Id.Value, OverwriteExisting: true), null, ct));

        // Now fail mid-stream with IOException during overwrite.
        stubProvider.StreamFactory = _ => Task.FromResult<Stream>(new InterruptingStream(failAfterBytes: 4));
        await Assert.ThrowsAsync<PersistenceException>(() =>
            downloadService.DownloadComicAsync(new DownloadComicRequest(comic.Id.Value, OverwriteExisting: true), null, ct));

        // Original completed content must still be intact and readable.
        Assert.True(await localStorage.ExistsAsync(comic.Id, ct));
        await using var readStream = await localStorage.OpenLocalReadAsync(comic.Id, ct);
        using var ms = new MemoryStream();
        await readStream.CopyToAsync(ms, ct);
        Assert.Equal(originalPayload, ms.ToArray());
    }

    /// <summary>
    /// Creates a sample <see cref="ComicBook"/> pointing to a stub storage provider.
    /// </summary>
    /// <param name="id">The comic identifier.</param>
    /// <param name="providerId">The storage provider identifier.</param>
    /// <param name="sizeBytes">The expected file size in bytes.</param>
    /// <returns>A configured <see cref="ComicBook"/>.</returns>
    private static ComicBook CreateComic(string id, string providerId, long sizeBytes)
    {
        return new ComicBook(
            ComicId.Create(id),
            $"Comic {id}",
            new ProviderContentReference(providerId, $"res-{id}"),
            new ComicFileInfo($"{id}.cbz", ComicFormat.Cbz, sizeBytes),
            BaseTime);
    }

    /// <summary>
    /// Synchronous <see cref="IProgress{T}"/> test double for deterministic progress assertions.
    /// </summary>
    /// <param name="onReport">The callback invoked on each report.</param>
    private sealed class SynchronousProgress(Action<DownloadProgress> onReport) : IProgress<DownloadProgress>
    {
        /// <inheritdoc />
        public void Report(DownloadProgress value) => onReport(value);
    }

    /// <summary>
    /// Controllable <see cref="IComicStorageProvider"/> test double.
    /// </summary>
    /// <param name="providerId">The provider identifier.</param>
    /// <param name="streamFactory">The factory delegate returning a content stream.</param>
    private sealed class StubStorageProvider(
        string providerId,
        Func<CancellationToken, Task<Stream>> streamFactory) : IComicStorageProvider
    {
        /// <summary>
        /// Tracks how many times <see cref="OpenReadAsync"/> was invoked.
        /// </summary>
        private int _openReadCalls;

        /// <summary>
        /// Gets the number of times <see cref="OpenReadAsync"/> was invoked.
        /// </summary>
        public int OpenReadCalls => Volatile.Read(ref _openReadCalls);

        /// <summary>
        /// Gets or sets the delegate producing the content stream.
        /// </summary>
        public Func<CancellationToken, Task<Stream>> StreamFactory { get; set; } = streamFactory;

        /// <inheritdoc />
        public string ProviderId { get; } = providerId;

        /// <inheritdoc />
        public Task<Stream> OpenReadAsync(ProviderContentReference contentReference, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _openReadCalls);
            return StreamFactory(cancellationToken);
        }

        /// <inheritdoc />
        public async Task DownloadAsync(
            ProviderContentReference contentReference,
            Stream destination,
            IProgress<DownloadProgress>? progress,
            CancellationToken cancellationToken)
        {
            await using var source = await OpenReadAsync(contentReference, cancellationToken);
            await source.CopyToAsync(destination, cancellationToken);
        }
    }

    /// <summary>
    /// Readable stream simulating a mid-transfer network interruption.
    /// </summary>
    /// <param name="failAfterBytes">The number of bytes emitted before throwing <see cref="IOException"/>.</param>
    private sealed class InterruptingStream(int failAfterBytes) : Stream
    {
        /// <summary>
        /// Tracks bytes emitted so far.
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
            var remaining = failAfterBytes - _emitted;
            if (remaining <= 0)
            {
                throw new IOException("Simulated network interruption.");
            }

            var toRead = Math.Min(count, remaining);
            Array.Fill(buffer, (byte)0x11, offset, toRead);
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
