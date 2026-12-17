using MComic.Domain.Exceptions;

namespace MComic.Domain.ValueObjects;

/// <summary>
/// Represents a single ordered page within a comic book.
/// </summary>
/// <param name="Index">The zero-based page index.</param>
/// <param name="ResourceKey">The provider-independent resource key or archive entry name for the page.</param>
/// <param name="Width">The optional page width in pixels.</param>
/// <param name="Height">The optional page height in pixels.</param>
/// <param name="ExternalReference">An optional provider content reference when the page is stored as an individual remote resource.</param>
public sealed record ComicPage(
    int Index,
    string ResourceKey,
    int? Width = null,
    int? Height = null,
    ProviderContentReference? ExternalReference = null)
{
    /// <summary>
    /// Gets the zero-based page index.
    /// </summary>
    public int Index { get; } = ValidateIndex(Index);

    /// <summary>
    /// Gets the resource key or entry path identifying this page within its comic source.
    /// </summary>
    public string ResourceKey { get; } = ValidateResourceKey(ResourceKey);

    /// <summary>
    /// Gets the optional page width in pixels.
    /// </summary>
    public int? Width { get; } = ValidateDimension(Width, nameof(Width));

    /// <summary>
    /// Gets the optional page height in pixels.
    /// </summary>
    public int? Height { get; } = ValidateDimension(Height, nameof(Height));

    /// <summary>
    /// Gets the optional provider content reference for pages backed by individual remote files.
    /// </summary>
    public ProviderContentReference? ExternalReference { get; } = ExternalReference;

    /// <summary>
    /// Validates that the page index is zero or greater.
    /// </summary>
    /// <param name="index">The page index to validate.</param>
    /// <returns>The validated page index.</returns>
    /// <exception cref="DomainValidationException">Thrown when <paramref name="index"/> is negative.</exception>
    private static int ValidateIndex(int index)
    {
        if (index < 0)
        {
            throw new DomainValidationException(
                "Page index cannot be negative.",
                nameof(Index));
        }

        return index;
    }

    /// <summary>
    /// Validates that the page resource key is non-empty.
    /// </summary>
    /// <param name="resourceKey">The resource key to validate.</param>
    /// <returns>The trimmed resource key.</returns>
    /// <exception cref="DomainValidationException">Thrown when <paramref name="resourceKey"/> is null, empty, or whitespace.</exception>
    private static string ValidateResourceKey(string resourceKey)
    {
        if (string.IsNullOrWhiteSpace(resourceKey))
        {
            throw new DomainValidationException(
                "Page resource key cannot be null, empty, or whitespace.",
                nameof(ResourceKey));
        }

        return resourceKey.Trim();
    }

    /// <summary>
    /// Validates that an optional image dimension is strictly positive.
    /// </summary>
    /// <param name="dimension">The optional dimension in pixels.</param>
    /// <param name="propertyName">The name of the dimension property.</param>
    /// <returns>The validated dimension.</returns>
    /// <exception cref="DomainValidationException">Thrown when <paramref name="dimension"/> is zero or negative.</exception>
    private static int? ValidateDimension(int? dimension, string propertyName)
    {
        if (dimension is <= 0)
        {
            throw new DomainValidationException(
                $"{propertyName} must be greater than zero when specified.",
                propertyName);
        }

        return dimension;
    }
}
