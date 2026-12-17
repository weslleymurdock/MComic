namespace MComic.Application.Contracts;

/// <summary>
/// Represents a request to discover comic collections from one or all registered content providers.
/// </summary>
/// <param name="ProviderId">The optional provider identifier. When omitted, all registered providers are queried.</param>
/// <param name="RootResourceId">An optional provider-scoped root resource identifier to scope discovery.</param>
public sealed record GetCollectionsRequest(
    string? ProviderId = null,
    string? RootResourceId = null);
