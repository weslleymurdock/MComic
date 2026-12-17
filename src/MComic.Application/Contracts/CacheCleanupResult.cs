namespace MComic.Application.Contracts;

/// <summary>
/// Summarizes the outcome of a cache or temporary-file cleanup operation.
/// </summary>
/// <param name="FilesDeleted">The number of files removed during the cleanup operation.</param>
/// <param name="BytesFreed">The total number of bytes reclaimed by deleting files.</param>
/// <param name="SkippedActiveFiles">The number of candidate files skipped because they were actively in use.</param>
public sealed record CacheCleanupResult(
    int FilesDeleted,
    long BytesFreed,
    int SkippedActiveFiles);
