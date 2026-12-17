namespace MComic.Application.Exceptions;

/// <summary>
/// Represents the base exception type for application-layer failures in MComic.
/// </summary>
/// <param name="message">The technical error message describing the failure.</param>
/// <param name="innerException">The optional inner exception that caused this failure.</param>
public class MComicApplicationException(string message, Exception? innerException = null)
    : Exception(message, innerException);
