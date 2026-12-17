namespace MComic.Application.Exceptions;

/// <summary>
/// Represents an error raised when no registered content or storage provider matches a requested provider identifier.
/// </summary>
/// <param name="providerId">The provider identifier that could not be resolved.</param>
public sealed class ProviderNotFoundException(string providerId)
    : NotFoundException("Provider", providerId)
{
    /// <summary>
    /// Gets the identifier of the provider that was not found.
    /// </summary>
    public string ProviderId { get; } = providerId;
}
