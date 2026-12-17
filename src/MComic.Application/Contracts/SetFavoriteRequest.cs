namespace MComic.Application.Contracts;

/// <summary>
/// Represents a request to change the favorite status of a comic book.
/// </summary>
/// <param name="ComicId">The unique identifier of the comic book.</param>
/// <param name="IsFavorite"><see langword="true"/> to mark the comic as a favorite; <see langword="false"/> to remove it from favorites.</param>
public sealed record SetFavoriteRequest(
    string ComicId,
    bool IsFavorite);
