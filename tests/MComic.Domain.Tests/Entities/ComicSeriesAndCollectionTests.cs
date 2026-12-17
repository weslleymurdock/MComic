using MComic.Domain.Entities;
using MComic.Domain.Exceptions;
using MComic.Domain.ValueObjects;
using Xunit;

namespace MComic.Domain.Tests.Entities;

/// <summary>
/// Verifies domain behavior and invariants of <see cref="ComicSeries"/> and <see cref="ComicCollection"/>.
/// </summary>
public sealed class ComicSeriesAndCollectionTests
{
    /// <summary>
    /// Verifies that <see cref="ComicSeries"/> prevents duplicate comics and validates reordering.
    /// </summary>
    [Fact]
    public void ComicSeries_ManagesOrderedComicsAndValidatesReordering()
    {
        var series = new ComicSeries(SeriesId.Create("series-1"), "  Sandman  ", "  Dark fantasy  ");
        var c1 = ComicId.Create("comic-1");
        var c2 = ComicId.Create("comic-2");
        var c3 = ComicId.Create("comic-3");

        Assert.Equal("Sandman", series.Name);
        Assert.Equal("Dark fantasy", series.Description);
        Assert.True(series.AddComic(c1));
        Assert.False(series.AddComic(c1));
        Assert.True(series.AddComic(c2));
        Assert.True(series.ContainsComic(c1));

        series.ReorderComics([c2, c1]);
        Assert.Equal([c2, c1], series.ComicIds);

        Assert.Throws<DomainValidationException>(() => series.ReorderComics([c1, c3]));
        Assert.Throws<DomainValidationException>(() => series.ReorderComics([c1, c1]));
        Assert.Throws<DomainValidationException>(() => series.Rename(" "));

        Assert.True(series.RemoveComic(c1));
        Assert.False(series.RemoveComic(c3));
        Assert.Single(series.ComicIds);
    }

    /// <summary>
    /// Verifies that <see cref="ComicCollection"/> prevents duplicates, supports provider source references, and validates names.
    /// </summary>
    [Fact]
    public void ComicCollection_ManagesComicsAndValidatesInvariants()
    {
        var sourceRef = new ProviderContentReference("google-drive", "folder-42");
        var collection = new ComicCollection(CollectionId.Create("col-1"), "  Classics  ", sourceReference: sourceRef);
        var c1 = ComicId.Create("comic-1");
        var c2 = ComicId.Create("comic-2");

        Assert.Equal("Classics", collection.Name);
        Assert.Equal(sourceRef, collection.SourceReference);
        Assert.True(collection.AddComic(c1));
        Assert.False(collection.AddComic(c1));
        Assert.True(collection.AddComic(c2));
        Assert.Equal(2, collection.ComicIds.Count);

        collection.Rename("Essential Classics");
        Assert.Equal("Essential Classics", collection.Name);

        Assert.True(collection.RemoveComic(c1));
        Assert.Single(collection.ComicIds);

        collection.Clear();
        Assert.Empty(collection.ComicIds);

        Assert.Throws<DomainValidationException>(() => new ComicCollection(default, "Name"));
        Assert.Throws<DomainValidationException>(() => new ComicCollection(CollectionId.Create("col-2"), ""));
        Assert.Throws<DomainValidationException>(() => collection.AddComic(default));
    }
}
