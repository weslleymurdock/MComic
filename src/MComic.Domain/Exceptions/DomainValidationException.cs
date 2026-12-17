namespace MComic.Domain.Exceptions;

/// <summary>
/// Represents an error raised when domain input or state fails validation.
/// </summary>
/// <param name="message">The message describing the validation failure.</param>
/// <param name="propertyName">The optional name of the invalid property or parameter.</param>
/// <param name="innerException">The optional inner exception that caused this error.</param>
public sealed class DomainValidationException(
    string message,
    string? propertyName = null,
    Exception? innerException = null)
    : DomainException(message, innerException)
{
    /// <summary>
    /// Gets the name of the property or parameter associated with the validation failure, if available.
    /// </summary>
    public string? PropertyName { get; } = propertyName;
}
