namespace MComic.Domain.Exceptions;

/// <summary>
/// Represents an error that occurs when a domain invariant or business rule is violated.
/// </summary>
/// <param name="message">The human-readable technical message describing the domain rule violation.</param>
/// <param name="innerException">The optional inner exception that caused this error.</param>
public class DomainException(string message, Exception? innerException = null)
    : Exception(message, innerException);
