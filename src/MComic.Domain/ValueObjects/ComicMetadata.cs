using MComic.Domain.Exceptions;

namespace MComic.Domain.ValueObjects;

/// <summary>
/// Represents optional publication and descriptive metadata associated with a comic book.
/// </summary>
/// <param name="writers">The optional list of comic writers.</param>
/// <param name="artists">The optional list of comic artists.</param>
/// <param name="publisher">The optional publisher name.</param>
/// <param name="publishedDate">The optional publication date.</param>
/// <param name="language">The optional BCP-47 or ISO language code of the comic content.</param>
/// <param name="summary">The optional editorial summary or synopsis.</param>
/// <param name="genres">The optional list of genres.</param>
/// <param name="tags">The optional list of user or catalog tags.</param>
public sealed class ComicMetadata(
    IEnumerable<string>? writers = null,
    IEnumerable<string>? artists = null,
    string? publisher = null,
    DateOnly? publishedDate = null,
    string? language = null,
    string? summary = null,
    IEnumerable<string>? genres = null,
    IEnumerable<string>? tags = null) : IEquatable<ComicMetadata>
{
    /// <summary>
    /// Gets an empty <see cref="ComicMetadata"/> instance with no populated metadata fields.
    /// </summary>
    public static ComicMetadata Empty { get; } = new();

    /// <summary>
    /// Gets the normalized list of writers credited for the comic book.
    /// </summary>
    public IReadOnlyList<string> Writers { get; } = ValidateAndNormalizeList(writers, nameof(Writers));

    /// <summary>
    /// Gets the normalized list of artists credited for the comic book.
    /// </summary>
    public IReadOnlyList<string> Artists { get; } = ValidateAndNormalizeList(artists, nameof(Artists));

    /// <summary>
    /// Gets the optional publisher name.
    /// </summary>
    public string? Publisher { get; } = NormalizeOptionalText(publisher);

    /// <summary>
    /// Gets the optional publication date.
    /// </summary>
    public DateOnly? PublishedDate { get; } = ValidatePublishedDate(publishedDate);

    /// <summary>
    /// Gets the optional language identifier of the comic book content.
    /// </summary>
    public string? Language { get; } = NormalizeOptionalText(language);

    /// <summary>
    /// Gets the optional editorial summary or synopsis.
    /// </summary>
    public string? Summary { get; } = NormalizeOptionalText(summary);

    /// <summary>
    /// Gets the normalized list of genres associated with the comic book.
    /// </summary>
    public IReadOnlyList<string> Genres { get; } = ValidateAndNormalizeList(genres, nameof(Genres));

    /// <summary>
    /// Gets the normalized list of tags associated with the comic book.
    /// </summary>
    public IReadOnlyList<string> Tags { get; } = ValidateAndNormalizeList(tags, nameof(Tags));

    /// <inheritdoc />
    public bool Equals(ComicMetadata? other)
    {
        if (other is null)
        {
            return false;
        }

        if (ReferenceEquals(this, other))
        {
            return true;
        }

        return string.Equals(Publisher, other.Publisher, StringComparison.Ordinal) &&
               PublishedDate == other.PublishedDate &&
               string.Equals(Language, other.Language, StringComparison.Ordinal) &&
               string.Equals(Summary, other.Summary, StringComparison.Ordinal) &&
               Writers.SequenceEqual(other.Writers, StringComparer.Ordinal) &&
               Artists.SequenceEqual(other.Artists, StringComparer.Ordinal) &&
               Genres.SequenceEqual(other.Genres, StringComparer.Ordinal) &&
               Tags.SequenceEqual(other.Tags, StringComparer.Ordinal);
    }

    /// <inheritdoc />
    public override bool Equals(object? obj) => Equals(obj as ComicMetadata);

    /// <inheritdoc />
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Publisher, StringComparer.Ordinal);
        hash.Add(PublishedDate);
        hash.Add(Language, StringComparer.Ordinal);
        hash.Add(Summary, StringComparer.Ordinal);
        hash.Add(Writers.Count);
        hash.Add(Artists.Count);
        hash.Add(Genres.Count);
        hash.Add(Tags.Count);
        return hash.ToHashCode();
    }

    /// <summary>
    /// Validates and normalizes an optional sequence of metadata strings, rejecting blank entries and removing duplicates.
    /// </summary>
    /// <param name="values">The optional sequence of strings to validate.</param>
    /// <param name="propertyName">The property name used in validation errors.</param>
    /// <returns>An immutable, deduplicated list of trimmed values.</returns>
    /// <exception cref="DomainValidationException">Thrown when any entry in <paramref name="values"/> is null, empty, or whitespace.</exception>
    private static IReadOnlyList<string> ValidateAndNormalizeList(
        IEnumerable<string>? values,
        string propertyName)
    {
        if (values is null)
        {
            return Array.Empty<string>();
        }

        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var item in values)
        {
            if (string.IsNullOrWhiteSpace(item))
            {
                throw new DomainValidationException(
                    $"{propertyName} cannot contain null, empty, or whitespace entries.",
                    propertyName);
            }

            var trimmed = item.Trim();
            if (seen.Add(trimmed))
            {
                result.Add(trimmed);
            }
        }

        return result.AsReadOnly();
    }

    /// <summary>
    /// Validates that the publication date, when specified, is within a realistic historical range.
    /// </summary>
    /// <param name="publishedDate">The optional publication date.</param>
    /// <returns>The validated publication date.</returns>
    /// <exception cref="DomainValidationException">Thrown when <paramref name="publishedDate"/> is earlier than year 1800.</exception>
    private static DateOnly? ValidatePublishedDate(DateOnly? publishedDate)
    {
        if (publishedDate is { Year: < 1800 })
        {
            throw new DomainValidationException(
                "Published date cannot be earlier than the year 1800.",
                nameof(PublishedDate));
        }

        return publishedDate;
    }

    /// <summary>
    /// Trims optional text and converts whitespace-only strings to <see langword="null"/>.
    /// </summary>
    /// <param name="value">The optional text value to normalize.</param>
    /// <returns>The trimmed string, or <see langword="null"/>.</returns>
    private static string? NormalizeOptionalText(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
