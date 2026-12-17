namespace MComic.Reader.Models;

/// <summary>
/// Describes an ordered page discovered within a comic content source.
/// </summary>
/// <param name="Index">The zero-based page index.</param>
/// <param name="ResourceKey">The normalized, source-scoped resource key or archive entry path.</param>
/// <param name="FileName">The leaf file name of the page image.</param>
/// <param name="Format">The detected or inferred image format.</param>
/// <param name="Width">The optional page width in pixels if already inspected.</param>
/// <param name="Height">The optional page height in pixels if already inspected.</param>
/// <param name="SizeBytes">The optional resource size in bytes when known by the source.</param>
/// <param name="IsCoverCandidate">Whether this page is identified as the primary cover candidate.</param>
public sealed record ReaderPageInfo(
    int Index,
    string ResourceKey,
    string FileName,
    ComicImageFormat Format,
    int? Width,
    int? Height,
    long? SizeBytes,
    bool IsCoverCandidate);
