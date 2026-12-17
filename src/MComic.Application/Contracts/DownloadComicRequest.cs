namespace MComic.Application.Contracts;

/// <summary>
/// Represents a request to download a comic book from its content provider into local storage.
/// </summary>
/// <param name="ComicId">The unique identifier of the comic book to download.</param>
/// <param name="OverwriteExisting">Whether to re-download and overwrite existing local content if already present.</param>
public sealed record DownloadComicRequest(
    string ComicId,
    bool OverwriteExisting = false);
