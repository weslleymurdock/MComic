using MComic.Domain.Exceptions;

namespace MComic.Domain.ValueObjects;

/// <summary>
/// Represents a provider-independent reference to content hosted by an external or local storage provider.
/// </summary>
public sealed record ProviderContentReference
{
    /// <summary>
    /// Initializes a new <see cref="ProviderContentReference"/> instance.
    /// </summary>
    /// <param name="providerId">The unique key identifying the content provider (for example, <c>google-drive</c> or <c>local</c>).</param>
    /// <param name="resourceId">The opaque, provider-scoped resource identifier.</param>
    /// <param name="sourceUri">An optional absolute URI pointing to the remote resource.</param>
    /// <exception cref="DomainValidationException">
    /// Thrown when <paramref name="providerId"/> or <paramref name="resourceId"/> is invalid, or when <paramref name="sourceUri"/> is not an absolute URI.
    /// </exception>
    public ProviderContentReference(string providerId, string resourceId, Uri? sourceUri = null)
    {
        if (string.IsNullOrWhiteSpace(providerId))
        {
            throw new DomainValidationException(
                "Provider identifier cannot be null, empty, or whitespace.",
                nameof(providerId));
        }

        if (string.IsNullOrWhiteSpace(resourceId))
        {
            throw new DomainValidationException(
                "Resource identifier cannot be null, empty, or whitespace.",
                nameof(resourceId));
        }

        if (sourceUri is not null && !sourceUri.IsAbsoluteUri)
        {
            throw new DomainValidationException(
                "Source URI must be an absolute URI when specified.",
                nameof(sourceUri));
        }

        ProviderId = providerId.Trim();
        ResourceId = resourceId.Trim();
        SourceUri = sourceUri;
    }

    /// <summary>
    /// Gets the unique key identifying the storage or content provider.
    /// </summary>
    public string ProviderId { get; }

    /// <summary>
    /// Gets the opaque identifier assigned to the resource by the provider.
    /// </summary>
    public string ResourceId { get; }

    /// <summary>
    /// Gets the optional absolute source URI associated with the resource.
    /// </summary>
    public Uri? SourceUri { get; }
}
