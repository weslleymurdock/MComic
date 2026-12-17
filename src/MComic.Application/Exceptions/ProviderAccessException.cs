namespace MComic.Application.Exceptions;

/// <summary>
/// Represents an error raised when an external content provider cannot be accessed or denies access to a resource.
/// </summary>
/// <param name="providerId">The identifier of the provider that reported the error.</param>
/// <param name="message">The technical error message describing the access failure.</param>
/// <param name="innerException">The optional inner exception returned by the provider implementation.</param>
public sealed class ProviderAccessException(
    string providerId,
    string message,
    Exception? innerException = null)
    : MComicApplicationException(message, innerException)
{
    /// <summary>
    /// Gets the identifier of the provider where the access error occurred.
    /// </summary>
    public string ProviderId { get; } = providerId;
}
