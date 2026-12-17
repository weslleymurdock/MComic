namespace MComic.Application.Contracts;

/// <summary>
/// Represents provider-independent comic publication metadata returned by application use cases.
/// </summary>
/// <param name="Writers">The list of credited writers.</param>
/// <param name="Artists">The list of credited artists.</param>
/// <param name="Publisher">The optional publisher name.</param>
/// <param name="PublishedDate">The optional publication date.</param>
/// <param name="Language">The optional content language code.</param>
/// <param name="Summary">The optional editorial summary.</param>
/// <param name="Genres">The list of genres.</param>
/// <param name="Tags">The list of tags.</param>
public sealed record ComicMetadataDto(
    IReadOnlyList<string> Writers,
    IReadOnlyList<string> Artists,
    string? Publisher,
    DateOnly? PublishedDate,
    string? Language,
    string? Summary,
    IReadOnlyList<string> Genres,
    IReadOnlyList<string> Tags);
