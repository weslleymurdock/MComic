using MComic.Domain.Exceptions;

namespace MComic.Domain.ValueObjects;

/// <summary>
/// Represents a unique, provider-independent identifier for a comic collection.
/// </summary>
public readonly record struct CollectionId
{
    /// <summary>
    /// Initializes a new validated <see cref="CollectionId"/> instance.
    /// </summary>
    /// <param name="value">The non-empty identifier value.</param>
    /// <exception cref="DomainValidationException">Thrown when <paramref name="value"/> is null, empty, or whitespace.</exception>
    public CollectionId(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new DomainValidationException(
                "Collection identifier cannot be null, empty, or whitespace.",
                nameof(value));
        }

        Value = value.Trim();
    }

    /// <summary>
    /// Gets the underlying identifier string.
    /// </summary>
    public string Value { get; }

    /// <summary>
    /// Creates a new <see cref="CollectionId"/> from the specified string value.
    /// </summary>
    /// <param name="value">The identifier value.</param>
    /// <returns>A validated <see cref="CollectionId"/>.</returns>
    public static CollectionId Create(string value) => new(value);

    /// <summary>
    /// Generates a new globally unique <see cref="CollectionId"/>.
    /// </summary>
    /// <returns>A newly generated <see cref="CollectionId"/>.</returns>
    public static CollectionId NewId() => new(Guid.NewGuid().ToString("N"));

    /// <inheritdoc />
    public override string ToString() => Value ?? string.Empty;
}
