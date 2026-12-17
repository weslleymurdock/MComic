namespace MComic.Application.Contracts;

/// <summary>
/// Represents a request to discover available comic books within a provider collection.
/// </summary>
/// <param name="ProviderId">The identifier of the content provider to query.</param>
/// <param name="CollectionResourceId">The provider-scoped identifier of the collection or folder to inspect.</param>
public sealed record DiscoverComicsRequest(
    string ProviderId,
    string CollectionResourceId);
