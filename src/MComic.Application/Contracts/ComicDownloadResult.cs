namespace MComic.Application.Contracts;

/// <summary>
/// Represents the outcome of a comic download operation.
/// </summary>
/// <param name="ComicId">The unique identifier of the downloaded comic book.</param>
/// <param name="AlreadyDownloaded">Indicates whether existing local content was reused without downloading again.</param>
/// <param name="Content">The local comic content descriptor.</param>
public sealed record ComicDownloadResult(
    string ComicId,
    bool AlreadyDownloaded,
    LocalComicContent Content);
