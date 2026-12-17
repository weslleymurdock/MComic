using MComic.Domain.Exceptions;
using MComic.Domain.ValueObjects;
using Xunit;

namespace MComic.Domain.Tests.ValueObjects;

/// <summary>
/// Verifies validation, normalization, and equality of <see cref="ComicMetadata"/>.
/// </summary>
public sealed class ComicMetadataTests
{
    /// <summary>
    /// Verifies that valid metadata trims text, deduplicates lists case-insensitively, and supports value equality.
    /// </summary>
    [Fact]
    public void ComicMetadata_NormalizesAndComparesByValue()
    {
        var first = new ComicMetadata(
            writers: [" Alan Moore ", "alan moore"],
            artists: ["Dave Gibbons"],
            publisher: " DC Comics ",
            publishedDate: new DateOnly(1986, 9, 1),
            language: " en-US ",
            summary: " Classic graphic novel. ",
            genres: ["Superhero", "Mystery"],
            tags: ["classic", "CLASSIC"]);

        var second = new ComicMetadata(
            writers: ["Alan Moore"],
            artists: ["Dave Gibbons"],
            publisher: "DC Comics",
            publishedDate: new DateOnly(1986, 9, 1),
            language: "en-US",
            summary: "Classic graphic novel.",
            genres: ["Superhero", "Mystery"],
            tags: ["classic"]);

        Assert.Single(first.Writers);
        Assert.Equal("Alan Moore", first.Writers[0]);
        Assert.Single(first.Tags);
        Assert.Equal("DC Comics", first.Publisher);
        Assert.Equal(first, second);
        Assert.Equal(first.GetHashCode(), second.GetHashCode());
    }

    /// <summary>
    /// Verifies that <see cref="ComicMetadata.Empty"/> has empty collections and null optional fields.
    /// </summary>
    [Fact]
    public void ComicMetadata_Empty_HasDefaultValues()
    {
        Assert.Empty(ComicMetadata.Empty.Writers);
        Assert.Empty(ComicMetadata.Empty.Artists);
        Assert.Empty(ComicMetadata.Empty.Genres);
        Assert.Empty(ComicMetadata.Empty.Tags);
        Assert.Null(ComicMetadata.Empty.Publisher);
        Assert.Null(ComicMetadata.Empty.PublishedDate);
    }

    /// <summary>
    /// Verifies that blank list entries and unrealistic publication dates are rejected.
    /// </summary>
    [Fact]
    public void ComicMetadata_RejectsInvalidValues()
    {
        Assert.Throws<DomainValidationException>(() => new ComicMetadata(writers: [""]));
        Assert.Throws<DomainValidationException>(() => new ComicMetadata(artists: ["  "]));
        Assert.Throws<DomainValidationException>(() => new ComicMetadata(genres: ["Action", ""]));
        Assert.Throws<DomainValidationException>(() => new ComicMetadata(tags: [" "]));
        Assert.Throws<DomainValidationException>(() => new ComicMetadata(publishedDate: new DateOnly(1799, 12, 31)));
    }
}
