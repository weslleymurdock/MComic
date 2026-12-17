namespace MComic.Application.Contracts;

/// <summary>
/// Represents the result of discovering or retrieving comic collections.
/// </summary>
/// <param name="Collections">The discovered or retrieved comic collections.</param>
public sealed record GetCollectionsResponse(
    IReadOnlyList<ComicCollectionDto> Collections);
