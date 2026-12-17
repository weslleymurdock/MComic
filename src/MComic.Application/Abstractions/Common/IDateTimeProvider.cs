namespace MComic.Application.Abstractions.Common;

/// <summary>
/// Provides the current timestamp for application and domain operations in a testable manner.
/// </summary>
public interface IDateTimeProvider
{
    /// <summary>
    /// Gets the current UTC date and time.
    /// </summary>
    DateTimeOffset UtcNow { get; }
}
