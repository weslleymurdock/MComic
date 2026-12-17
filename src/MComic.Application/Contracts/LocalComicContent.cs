using MComic.Domain.ValueObjects;

namespace MComic.Application.Contracts;

/// <summary>
/// Represents metadata describing a comic book stored locally for offline reading.
/// </summary>
/// <param name="ComicId">The unique identifier of the locally stored comic book.</param>
/// <param name="RelativePath">The application-relative storage path to the local comic file or directory.</param>
/// <param name="FileInfo">The validated file information and format of the stored comic.</param>
/// <param name="StoredAt">The timestamp when the comic content was saved locally.</param>
public sealed record LocalComicContent(
    ComicId ComicId,
    string RelativePath,
    ComicFileInfo FileInfo,
    DateTimeOffset StoredAt);
