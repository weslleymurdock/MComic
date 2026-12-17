namespace MComic.Application.Contracts;

/// <summary>
/// Represents a provider-independent summary of a comic collection.
/// </summary>
/// <param name="Id">The unique identifier of the collection.</param>
/// <param name="Name">The display name of the collection.</param>
/// <param name="Description">The optional description of the collection.</param>
/// <param name="ComicCount">The number of comics currently associated with the collection.</param>
/// <param name="ProviderId">The optional provider identifier if this collection originates from an external provider.</param>
/// <param name="SourceResourceId">The optional provider-scoped resource identifier for this collection.</param>
public sealed record ComicCollectionDto(
    string Id,
    string Name,
    string? Description,
    int ComicCount,
    string? ProviderId,
    string? SourceResourceId);
