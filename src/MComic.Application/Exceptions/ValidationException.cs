namespace MComic.Application.Exceptions;

/// <summary>
/// Represents an application-level input or contract validation failure.
/// </summary>
/// <param name="message">The summary message describing the validation error.</param>
/// <param name="errors">The collection of specific validation error messages.</param>
/// <param name="innerException">The optional inner exception that caused this failure.</param>
public sealed class ValidationException(
    string message,
    IReadOnlyList<string>? errors = null,
    Exception? innerException = null)
    : MComicApplicationException(message, innerException)
{
    /// <summary>
    /// Gets the list of validation error messages associated with this failure.
    /// </summary>
    public IReadOnlyList<string> Errors { get; } = errors is { Count: > 0 }
        ? errors
        : [message];
}
