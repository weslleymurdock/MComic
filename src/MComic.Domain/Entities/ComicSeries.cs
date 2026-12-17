using MComic.Domain.Exceptions;
using MComic.Domain.ValueObjects;

namespace MComic.Domain.Entities;

/// <summary>
/// Represents a comic series that groups related comic books in reading order.
/// </summary>
/// <param name="id">The unique series identifier.</param>
/// <param name="name">The display name of the series.</param>
/// <param name="description">An optional description of the series.</param>
/// <param name="coverReference">An optional provider-independent reference to the series cover image.</param>
public sealed class ComicSeries(
    SeriesId id,
    string name,
    string? description = null,
    ProviderContentReference? coverReference = null)
{
    /// <summary>
    /// Stores the ordered comic book identifiers belonging to this series.
    /// </summary>
    private readonly List<ComicId> _comicIds = [];

    /// <summary>
    /// Gets the unique, provider-independent identifier of the series.
    /// </summary>
    public SeriesId Id { get; } = ValidateId(id);

    /// <summary>
    /// Gets the display name of the series.
    /// </summary>
    public string Name { get; private set; } = ValidateName(name);

    /// <summary>
    /// Gets the optional description of the series.
    /// </summary>
    public string? Description { get; private set; } = NormalizeOptionalText(description);

    /// <summary>
    /// Gets the optional provider-independent reference to the series cover image.
    /// </summary>
    public ProviderContentReference? CoverReference { get; private set; } = coverReference;

    /// <summary>
    /// Gets the ordered list of comic book identifiers belonging to this series.
    /// </summary>
    public IReadOnlyList<ComicId> ComicIds => _comicIds.AsReadOnly();

    /// <summary>
    /// Renames the series.
    /// </summary>
    /// <param name="name">The new non-empty series name.</param>
    /// <exception cref="DomainValidationException">Thrown when <paramref name="name"/> is null, empty, or whitespace.</exception>
    public void Rename(string name)
    {
        Name = ValidateName(name);
    }

    /// <summary>
    /// Updates the optional series description.
    /// </summary>
    /// <param name="description">The new description, or <see langword="null"/> to clear it.</param>
    public void UpdateDescription(string? description)
    {
        Description = NormalizeOptionalText(description);
    }

    /// <summary>
    /// Sets or clears the series cover image reference.
    /// </summary>
    /// <param name="coverReference">The new cover reference, or <see langword="null"/> to clear it.</param>
    public void SetCover(ProviderContentReference? coverReference)
    {
        CoverReference = coverReference;
    }

    /// <summary>
    /// Adds a comic book identifier to the series if it is not already present.
    /// </summary>
    /// <param name="comicId">The comic book identifier to add.</param>
    /// <returns><see langword="true"/> if the comic was added; <see langword="false"/> if it was already in the series.</returns>
    /// <exception cref="DomainValidationException">Thrown when <paramref name="comicId"/> is uninitialized.</exception>
    public bool AddComic(ComicId comicId)
    {
        ValidateComicId(comicId);

        if (_comicIds.Contains(comicId))
        {
            return false;
        }

        _comicIds.Add(comicId);
        return true;
    }

    /// <summary>
    /// Removes a comic book identifier from the series.
    /// </summary>
    /// <param name="comicId">The comic book identifier to remove.</param>
    /// <returns><see langword="true"/> if the comic was removed; otherwise, <see langword="false"/>.</returns>
    /// <exception cref="DomainValidationException">Thrown when <paramref name="comicId"/> is uninitialized.</exception>
    public bool RemoveComic(ComicId comicId)
    {
        ValidateComicId(comicId);
        return _comicIds.Remove(comicId);
    }

    /// <summary>
    /// Determines whether the specified comic book identifier belongs to the series.
    /// </summary>
    /// <param name="comicId">The comic book identifier to check.</param>
    /// <returns><see langword="true"/> if the series contains the comic; otherwise, <see langword="false"/>.</returns>
    public bool ContainsComic(ComicId comicId) => _comicIds.Contains(comicId);

    /// <summary>
    /// Replaces the reading order of comics within the series.
    /// </summary>
    /// <param name="orderedComicIds">The complete set of unique comic identifiers currently belonging to the series in the desired order.</param>
    /// <exception cref="DomainValidationException">
    /// Thrown when <paramref name="orderedComicIds"/> is null, contains uninitialized or duplicate identifiers, or does not match the current series members.
    /// </exception>
    public void ReorderComics(IEnumerable<ComicId> orderedComicIds)
    {
        if (orderedComicIds is null)
        {
            throw new DomainValidationException(
                "Ordered comic identifiers cannot be null.",
                nameof(orderedComicIds));
        }

        var newOrder = orderedComicIds.ToList();
        var seen = new HashSet<ComicId>();

        foreach (var comicId in newOrder)
        {
            ValidateComicId(comicId);
            if (!seen.Add(comicId))
            {
                throw new DomainValidationException(
                    $"Duplicate comic identifier '{comicId.Value}' found while reordering series.",
                    nameof(orderedComicIds));
            }
        }

        if (newOrder.Count != _comicIds.Count || !seen.SetEquals(_comicIds))
        {
            throw new DomainValidationException(
                "Reordered comic identifiers must contain the exact same comics currently in the series.",
                nameof(orderedComicIds));
        }

        _comicIds.Clear();
        _comicIds.AddRange(newOrder);
    }

    /// <summary>
    /// Validates that the series identifier is initialized.
    /// </summary>
    /// <param name="id">The series identifier to validate.</param>
    /// <returns>The validated <see cref="SeriesId"/>.</returns>
    /// <exception cref="DomainValidationException">Thrown when <paramref name="id"/> is uninitialized.</exception>
    private static SeriesId ValidateId(SeriesId id)
    {
        if (string.IsNullOrWhiteSpace(id.Value))
        {
            throw new DomainValidationException(
                "Series identifier must be initialized.",
                nameof(id));
        }

        return id;
    }

    /// <summary>
    /// Validates that a comic identifier is initialized.
    /// </summary>
    /// <param name="comicId">The comic identifier to validate.</param>
    /// <exception cref="DomainValidationException">Thrown when <paramref name="comicId"/> is uninitialized.</exception>
    private static void ValidateComicId(ComicId comicId)
    {
        if (string.IsNullOrWhiteSpace(comicId.Value))
        {
            throw new DomainValidationException(
                "Comic identifier must be initialized.",
                nameof(comicId));
        }
    }

    /// <summary>
    /// Validates that the series name is non-empty.
    /// </summary>
    /// <param name="name">The series name to validate.</param>
    /// <returns>The trimmed series name.</returns>
    /// <exception cref="DomainValidationException">Thrown when <paramref name="name"/> is null, empty, or whitespace.</exception>
    private static string ValidateName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new DomainValidationException(
                "Series name cannot be null, empty, or whitespace.",
                nameof(name));
        }

        return name.Trim();
    }

    /// <summary>
    /// Trims optional text and converts whitespace-only strings to <see langword="null"/>.
    /// </summary>
    /// <param name="value">The optional text to normalize.</param>
    /// <returns>The trimmed string, or <see langword="null"/>.</returns>
    private static string? NormalizeOptionalText(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
