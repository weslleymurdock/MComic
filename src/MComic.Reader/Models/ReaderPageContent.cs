namespace MComic.Reader.Models;

/// <summary>
/// Encapsulates a loaded comic page's metadata and readable image stream with explicit disposal ownership.
/// </summary>
/// <param name="page">The page descriptor enriched with validated dimensions and format.</param>
/// <param name="metadata">The validated binary image metadata.</param>
/// <param name="content">The readable stream positioned at the start of the image payload.</param>
/// <remarks>
/// Callers own the returned <see cref="ReaderPageContent"/> instance and MUST dispose it via
/// <see cref="DisposeAsync"/> or <see cref="Dispose"/> once image consumption finishes so any underlying
/// file stream and active cache lease are released promptly.
/// </remarks>
public sealed class ReaderPageContent(
    ReaderPageInfo page,
    ImageMetadata metadata,
    Stream content) : IAsyncDisposable, IDisposable
{
    /// <summary>
    /// Tracks whether this page content handle has already been disposed.
    /// </summary>
    private int _disposed;

    /// <summary>
    /// Gets the page descriptor enriched with validated image metadata.
    /// </summary>
    public ReaderPageInfo Page { get; } = page ?? throw new ArgumentNullException(nameof(page));

    /// <summary>
    /// Gets the validated binary image metadata for this page.
    /// </summary>
    public ImageMetadata Metadata { get; } = metadata ?? throw new ArgumentNullException(nameof(metadata));

    /// <summary>
    /// Gets the readable stream containing the page image bytes.
    /// </summary>
    public Stream Content { get; } = content ?? throw new ArgumentNullException(nameof(content));

    /// <inheritdoc />
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            Content.Dispose();
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            await Content.DisposeAsync().ConfigureAwait(false);
        }
    }
}
