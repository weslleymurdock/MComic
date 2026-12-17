using MComic.Domain.Exceptions;
using MComic.Domain.ValueObjects;

namespace MComic.Domain.Entities;

/// <summary>
/// Represents a logical collection of comic books, either discovered from a content provider or curated locally.
/// </summary>
/// <param name="id">The unique collection identifier.</param>
/// <param name="name">The display name of the collection.</param>
/// <param name="description">An optional description of the collection.</param>
/// <param name="sourceReference">An optional provider-independent reference when the collection originates from an external provider.</param>
public sealed class ComicCollection(
    CollectionId id,
    string name,
    string? description = null,
    ProviderContentReference? sourceReference = null)
{
    /// <summary>
    /// Stores the unique comic book identifiers organized in this collection.
    /// </summary>
    private readonly List<ComicId> _comicIds = [];

    /// <summary>
    /// Gets the unique, provider-independent identifier of the collection.
    /// </summary>
    public CollectionId Id { get; } = ValidateId(id);

    /// <summary>
    /// Gets the display name of the collection.
    /// </summary>
    public string Name { get; private set; } = ValidateName(name);

    /// <summary>
    /// Gets the optional description of the collection.
    /// </summary>
    public string? Description { get; private set; } = NormalizeOptionalText(description);

    /// <summary>
    /// Gets the optional provider content reference if this collection maps to a remote provider container.
    /// </summary>
    public ProviderContentReference? SourceReference { get; } = sourceReference;

    /// <summary>
    /// Gets the list of comic book identifiers belonging to this collection.
    /// </summary>
    public IReadOnlyList<ComicId> ComicIds => _comicIds.AsReadOnly();

    /// <summary>
    /// Renames the collection.
    /// </summary>
    /// <param name="name">The new non-empty collection name.</param>
    /// <exception cref="DomainValidationException">Thrown when <paramref name="name"/> is null, empty, or whitespace.</exception>
    public void Rename(string name)
    {
        Name = ValidateName(name);
    }

    /// <summary>
    /// Updates the optional collection description.
    /// </summary>
    /// <param name="description">The new description, or <see langword="null"/> to clear it.</param>
    public void UpdateDescription(string? description)
    {
        Description = NormalizeOptionalText(description);
    }

    /// <summary>
    /// Adds a comic book identifier to the collection if it is not already present.
    /// </summary>
    /// <param name="comicId">The comic book identifier to add.</param>
    /// <returns><see langword="true"/> if the comic was added; <see langword="false"/> if it was already in the collection.</returns>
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
    /// Removes a comic book identifier from the collection.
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
    /// Determines whether the specified comic book identifier is in the collection.
    /// </summary>
    /// <param name="comicId">The comic book identifier to check.</param>
    /// <returns><see langword="true"/> if the collection contains the comic; otherwise, <see langword="false"/>.</returns>
    public bool ContainsComic(ComicId comicId) => _comicIds.Contains(comicId);

    /// <summary>
    /// Removes all comic book identifiers from the collection.
    /// </summary>
    public void Clear()
    {
        _comicIds.Clear();
    }

    /// <summary>
    /// Validates that the collection identifier is initialized.
    /// </summary>
    /// <param name="id">The collection identifier to validate.</param>
    /// <returns>The validated <see cref="CollectionId"/>.</returns>
    /// <exception cref="DomainValidationException">Thrown when <paramref name="id"/> is uninitialized.</exception>
    private static CollectionId ValidateId(CollectionId id)
    {
        if (string.IsNullOrWhiteSpace(id.Value))
        {
            throw new DomainValidationException(
                "Collection identifier must be initialized.",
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
    /// Validates that the collection name is non-empty.
    /// </summary>
    /// <param name="name">The collection name to validate.</param>
    /// <returns>The trimmed collection name.</returns>
    /// <exception cref="DomainValidationException">Thrown when <paramref name="name"/> is null, empty, or whitespace.</exception>
    private static string ValidateName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new DomainValidationException(
                "Collection name cannot be null, empty, or whitespace.",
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
