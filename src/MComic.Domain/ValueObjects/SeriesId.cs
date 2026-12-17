using MComic.Domain.Exceptions;

namespace MComic.Domain.ValueObjects;

/// <summary>
/// Represents a unique, provider-independent identifier for a comic series.
/// </summary>
public readonly record struct SeriesId
{
    /// <summary>
    /// Initializes a new validated <see cref="SeriesId"/> instance.
    /// </summary>
    /// <param name="value">The non-empty identifier value.</param>
    /// <exception cref="DomainValidationException">Thrown when <paramref name="value"/> is null, empty, or whitespace.</exception>
    public SeriesId(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new DomainValidationException(
                "Series identifier cannot be null, empty, or whitespace.",
                nameof(value));
        }

        Value = value.Trim();
    }

    /// <summary>
    /// Gets the underlying identifier string.
    /// </summary>
    public string Value { get; }

    /// <summary>
    /// Creates a new <see cref="SeriesId"/> from the specified string value.
    /// </summary>
    /// <param name="value">The identifier value.</param>
    /// <returns>A validated <see cref="SeriesId"/>.</returns>
    public static SeriesId Create(string value) => new(value);

    /// <summary>
    /// Generates a new globally unique <see cref="SeriesId"/>.
    /// </summary>
    /// <returns>A newly generated <see cref="SeriesId"/>.</returns>
    public static SeriesId NewId() => new(Guid.NewGuid().ToString("N"));

    /// <inheritdoc />
    public override string ToString() => Value ?? string.Empty;
}
