namespace MComic.Application.Contracts;

/// <summary>
/// Describes a single file stored in a disposable cache directory.
/// </summary>
/// <param name="RelativePath">The storage-relative path of the cached file.</param>
/// <param name="Category">The logical cache category containing the file.</param>
/// <param name="SizeBytes">The size of the file in bytes.</param>
/// <param name="LastModifiedUtc">The UTC timestamp when the file was last written.</param>
public sealed record CacheEntryInfo(
    string RelativePath,
    CacheCategory Category,
    long SizeBytes,
    DateTimeOffset LastModifiedUtc);
