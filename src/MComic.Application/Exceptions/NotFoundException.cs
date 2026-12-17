namespace MComic.Application.Exceptions;

/// <summary>
/// Represents an error raised when a requested resource, comic, collection, or provider cannot be found.
/// </summary>
/// <param name="resourceType">The logical type name of the missing resource.</param>
/// <param name="resourceKey">The identifier or key that was not found.</param>
/// <param name="innerException">The optional inner exception that caused this failure.</param>
public class NotFoundException(
    string resourceType,
    string resourceKey,
    Exception? innerException = null)
    : MComicApplicationException($"{resourceType} '{resourceKey}' was not found.", innerException)
{
    /// <summary>
    /// Gets the logical type name of the missing resource.
    /// </summary>
    public string ResourceType { get; } = resourceType;

    /// <summary>
    /// Gets the identifier or key of the missing resource.
    /// </summary>
    public string ResourceKey { get; } = resourceKey;
}
