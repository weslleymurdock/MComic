using MComic.Domain.Enums;

namespace MComic.Application.Exceptions;

/// <summary>
/// Represents an error raised when an operation encounters an unsupported comic format.
/// </summary>
/// <param name="format">The unsupported comic format.</param>
/// <param name="message">An optional custom technical message.</param>
public sealed class UnsupportedComicFormatException(
    ComicFormat format,
    string? message = null)
    : MComicApplicationException(message ?? $"Comic format '{format}' is not supported.")
{
    /// <summary>
    /// Gets the unsupported comic format value.
    /// </summary>
    public ComicFormat Format { get; } = format;
}
