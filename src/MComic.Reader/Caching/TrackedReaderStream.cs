using MComic.Application.Abstractions.Storage;

namespace MComic.Reader.Caching;

/// <summary>
/// Wraps a readable stream so an associated <see cref="IStorageResourceLeaseTracker"/> lease or cleanup handle
/// is deterministically released when the stream is disposed.
/// </summary>
/// <param name="innerStream">The underlying readable stream.</param>
/// <param name="lease">The disposable resource lease owned by this stream.</param>
internal sealed class TrackedReaderStream(Stream innerStream, IDisposable lease) : Stream
{
    /// <summary>
    /// Tracks whether disposal has already executed.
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
                lease.Dispose();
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
                lease.Dispose();
            }
        }

        await base.DisposeAsync().ConfigureAwait(false);
    }
}
