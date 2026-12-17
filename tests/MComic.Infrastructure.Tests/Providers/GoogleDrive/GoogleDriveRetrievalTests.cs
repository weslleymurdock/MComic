using System.Net;
using System.Net.Http.Headers;
using MComic.Application.Abstractions.Providers;
using MComic.Application.Contracts;
using MComic.Application.Exceptions;
using MComic.Domain.ValueObjects;
using MComic.Infrastructure.Providers.GoogleDrive;
using MComic.Infrastructure.Tests.TestHelpers;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace MComic.Infrastructure.Tests.Providers.GoogleDrive;

/// <summary>
/// Integration-style tests for Google Drive file streaming and downloads via <see cref="IComicStorageProvider"/>.
/// </summary>
public sealed class GoogleDriveRetrievalTests
{
    /// <summary>
    /// Verifies that <see cref="IComicStorageProvider.OpenReadAsync"/> streams content directly and disposes the underlying response when closed.
    /// </summary>
    [Fact]
    public async Task OpenReadAsync_ValidFile_StreamsBytesAndDisposesUnderlyingStream()
    {
        var payload = new byte[4096];
        Random.Shared.NextBytes(payload);
        var trackingStream = new TrackingReadableStream(payload);

        var handler = new StubHttpMessageHandler((request, _, _) =>
        {
            Assert.Contains("alt=media", request.RequestUri!.Query, StringComparison.Ordinal);

            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StreamContent(trackingStream),
            };
            response.Content.Headers.ContentLength = payload.Length;
            response.Content.Headers.ContentType = new MediaTypeHeaderValue("application/vnd.comicbook+zip");
            return Task.FromResult(response);
        });

        using var serviceProvider = GoogleDriveTestHarness.BuildServiceProvider(handler);
        var storageProvider = serviceProvider.GetRequiredService<IComicProviderRegistry>()
            .GetStorageProvider(GoogleDriveProviderConstants.ProviderId);

        byte[] downloaded;
        await using (var stream = await storageProvider.OpenReadAsync(
            new ProviderContentReference(GoogleDriveProviderConstants.ProviderId, "stream_file_01"),
            TestContext.Current.CancellationToken))
        {
            using var ms = new MemoryStream();
            await stream.CopyToAsync(ms, TestContext.Current.CancellationToken);
            downloaded = ms.ToArray();
        }

        Assert.Equal(payload, downloaded);
        Assert.True(trackingStream.WasDisposed);
    }

    /// <summary>
    /// Verifies that <see cref="IComicStorageProvider.DownloadAsync"/> streams multi-chunk large payloads incrementally and reports progress.
    /// </summary>
    [Fact]
    public async Task DownloadAsync_LargePayload_StreamsInChunksAndReportsProgress()
    {
        const int totalBytes = 256 * 1024;
        var payload = new byte[totalBytes];
        for (var i = 0; i < payload.Length; i++)
        {
            payload[i] = (byte)(i % 251);
        }

        var handler = new StubHttpMessageHandler((_, _, _) =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StreamContent(new MemoryStream(payload)),
            };
            response.Content.Headers.ContentLength = totalBytes;
            return Task.FromResult(response);
        });

        using var serviceProvider = GoogleDriveTestHarness.BuildServiceProvider(
            handler,
            configureOptions: options => options.DownloadBufferSize = 16 * 1024);

        var storageProvider = serviceProvider.GetRequiredService<IComicProviderRegistry>()
            .GetStorageProvider(GoogleDriveProviderConstants.ProviderId);

        var reportedProgress = new List<DownloadProgress>();
        var progress = new SynchronousProgress<DownloadProgress>(reportedProgress.Add);
        using var destination = new MemoryStream();

        await storageProvider.DownloadAsync(
            new ProviderContentReference(GoogleDriveProviderConstants.ProviderId, "large_cbz_01"),
            destination,
            progress,
            TestContext.Current.CancellationToken);

        Assert.Equal(payload, destination.ToArray());
        Assert.True(reportedProgress.Count >= 16);
        Assert.Equal(totalBytes, reportedProgress[^1].BytesDownloaded);
        Assert.Equal(totalBytes, reportedProgress[^1].TotalBytes);
        Assert.Equal(100.0, reportedProgress[^1].Percentage);
    }

    /// <summary>
    /// Verifies that missing files (404) throw <see cref="NotFoundException"/> and permission errors (403) throw <see cref="ProviderAccessException"/>.
    /// </summary>
    [Fact]
    public async Task OpenReadAsync_MissingAndForbiddenFiles_ThrowExpectedExceptions()
    {
        var handler = new StubHttpMessageHandler((request, _, _) =>
        {
            if (request.RequestUri!.PathAndQuery.Contains("missing_file", StringComparison.Ordinal))
            {
                return Task.FromResult(StubHttpMessageHandler.DriveErrorResponse(
                    HttpStatusCode.NotFound,
                    "notFound",
                    "File not found."));
            }

            return Task.FromResult(StubHttpMessageHandler.DriveErrorResponse(
                HttpStatusCode.Forbidden,
                "cannotDownloadFile",
                "The user cannot download this file."));
        });

        using var serviceProvider = GoogleDriveTestHarness.BuildServiceProvider(handler);
        var storageProvider = serviceProvider.GetRequiredService<IComicProviderRegistry>()
            .GetStorageProvider(GoogleDriveProviderConstants.ProviderId);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            storageProvider.OpenReadAsync(
                new ProviderContentReference(GoogleDriveProviderConstants.ProviderId, "missing_file"),
                TestContext.Current.CancellationToken));

        await Assert.ThrowsAsync<ProviderAccessException>(() =>
            storageProvider.OpenReadAsync(
                new ProviderContentReference(GoogleDriveProviderConstants.ProviderId, "locked_file"),
                TestContext.Current.CancellationToken));
    }

    /// <summary>
    /// Verifies that network/I/O failures during streaming propagate as <see cref="ProviderAccessException"/>.
    /// </summary>
    [Fact]
    public async Task DownloadAsync_StreamIoFailure_ThrowsProviderAccessException()
    {
        var handler = new StubHttpMessageHandler((_, _, _) =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StreamContent(new FailingReadStream()),
            };
            return Task.FromResult(response);
        });

        using var serviceProvider = GoogleDriveTestHarness.BuildServiceProvider(handler);
        var storageProvider = serviceProvider.GetRequiredService<IComicProviderRegistry>()
            .GetStorageProvider(GoogleDriveProviderConstants.ProviderId);

        using var destination = new MemoryStream();
        await Assert.ThrowsAsync<ProviderAccessException>(() =>
            storageProvider.DownloadAsync(
                new ProviderContentReference(GoogleDriveProviderConstants.ProviderId, "broken_stream_file"),
                destination,
                progress: null,
                TestContext.Current.CancellationToken));
    }

    /// <summary>
    /// Verifies that caller cancellation propagates as <see cref="OperationCanceledException"/> and is never wrapped as a provider failure.
    /// </summary>
    [Fact]
    public async Task OpenReadAsync_CanceledToken_ThrowsOperationCanceledException()
    {
        var handler = new StubHttpMessageHandler((_, _, ct) =>
        {
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        });

        using var serviceProvider = GoogleDriveTestHarness.BuildServiceProvider(handler);
        var storageProvider = serviceProvider.GetRequiredService<IComicProviderRegistry>()
            .GetStorageProvider(GoogleDriveProviderConstants.ProviderId);

        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            storageProvider.OpenReadAsync(
                new ProviderContentReference(GoogleDriveProviderConstants.ProviderId, "any_file"),
                cts.Token));

        Assert.Equal(0, handler.CallCount);
    }

    /// <summary>
    /// A readable memory-backed stream that tracks whether it has been disposed.
    /// </summary>
    /// <param name="data">The backing byte array.</param>
    private sealed class TrackingReadableStream(byte[] data) : MemoryStream(data, writable: false)
    {
        /// <summary>
        /// Gets a value indicating whether <see cref="Dispose(bool)"/> or <see cref="DisposeAsync"/> was called.
        /// </summary>
        public bool WasDisposed { get; private set; }

        /// <inheritdoc />
        protected override void Dispose(bool disposing)
        {
            WasDisposed = true;
            base.Dispose(disposing);
        }

        /// <inheritdoc />
        public override ValueTask DisposeAsync()
        {
            WasDisposed = true;
            return base.DisposeAsync();
        }
    }

    /// <summary>
    /// A stream that throws an <see cref="IOException"/> on read to simulate a mid-download network drop.
    /// </summary>
    private sealed class FailingReadStream : Stream
    {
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
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        /// <inheritdoc />
        public override void Flush()
        {
        }

        /// <inheritdoc />
        public override int Read(byte[] buffer, int offset, int count) => throw new IOException("Simulated stream drop.");

        /// <inheritdoc />
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            throw new IOException("Simulated stream drop.");

        /// <inheritdoc />
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        /// <inheritdoc />
        public override void SetLength(long value) => throw new NotSupportedException();

        /// <inheritdoc />
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    /// <summary>
    /// Synchronous <see cref="IProgress{T}"/> implementation avoiding thread-pool races in assertions.
    /// </summary>
    /// <typeparam name="T">The progress payload type.</typeparam>
    /// <param name="callback">The callback invoked on every report.</param>
    private sealed class SynchronousProgress<T>(Action<T> callback) : IProgress<T>
    {
        /// <inheritdoc />
        public void Report(T value) => callback(value);
    }
}
