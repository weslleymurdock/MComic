namespace MComic.Application.Contracts;

/// <summary>
/// Represents the result of discovering comic books from a content provider collection.
/// </summary>
/// <param name="ProviderId">The identifier of the content provider queried.</param>
/// <param name="CollectionResourceId">The provider-scoped identifier of the queried collection.</param>
/// <param name="Comics">The discovered comic summaries.</param>
public sealed record DiscoverComicsResponse(
    string ProviderId,
    string CollectionResourceId,
    IReadOnlyList<ComicSummaryDto> Comics);
