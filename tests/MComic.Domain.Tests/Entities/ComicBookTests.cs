using MComic.Domain.Entities;
using MComic.Domain.Enums;
using MComic.Domain.Exceptions;
using MComic.Domain.ValueObjects;
using Xunit;

namespace MComic.Domain.Tests.Entities;

/// <summary>
/// Verifies creation, invariants, page indexing, series assignment, reading progress, and favorite transitions on <see cref="ComicBook"/>.
/// </summary>
public sealed class ComicBookTests
{
    /// <summary>
    /// Fixed reference timestamp for deterministic tests.
    /// </summary>
    private static readonly DateTimeOffset BaseTime = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// Verifies that a valid <see cref="ComicBook"/> initializes with expected defaults and normalized fields.
    /// </summary>
    [Fact]
    public void CreateComicBook_WithValidArguments_InitializesCorrectly()
    {
        var comic = CreateSampleComic(declaredPageCount: 12);

        Assert.Equal("comic-1", comic.Id.Value);
        Assert.Equal("Watchmen #1", comic.Title);
        Assert.Equal(ComicFormat.Cbz, comic.Format);
        Assert.Equal(12, comic.PageCount);
        Assert.False(comic.IsFavorite);
        Assert.Equal(ComicMetadata.Empty, comic.Metadata);
        Assert.False(comic.ReadingProgress.HasStarted);
    }

    /// <summary>
    /// Verifies that invalid constructor arguments are rejected.
    /// </summary>
    [Fact]
    public void CreateComicBook_WithInvalidArguments_ThrowsDomainValidationException()
    {
        var contentRef = new ProviderContentReference("google-drive", "res-1");
        var fileInfo = new ComicFileInfo("issue1.cbz", ComicFormat.Cbz);

        Assert.Throws<DomainValidationException>(() =>
            new ComicBook(default, "Title", contentRef, fileInfo, BaseTime));
        Assert.Throws<DomainValidationException>(() =>
            new ComicBook(ComicId.Create("c1"), "  ", contentRef, fileInfo, BaseTime));
        Assert.Throws<DomainValidationException>(() =>
            new ComicBook(ComicId.Create("c1"), "Title", null!, fileInfo, BaseTime));
        Assert.Throws<DomainValidationException>(() =>
            new ComicBook(ComicId.Create("c1"), "Title", contentRef, null!, BaseTime));
        Assert.Throws<DomainValidationException>(() =>
            new ComicBook(ComicId.Create("c1"), "Title", contentRef, fileInfo, BaseTime, declaredPageCount: -1));
    }

    /// <summary>
    /// Verifies that <see cref="ComicBook.SetPages"/> orders pages contiguously and rejects gaps or duplicates.
    /// </summary>
    [Fact]
    public void SetPages_OrdersContiguousPages_AndRejectsInvalidSequences()
    {
        var comic = CreateSampleComic();

        comic.SetPages(
            [
                new ComicPage(1, "002.jpg"),
                new ComicPage(0, "001.jpg"),
                new ComicPage(2, "003.jpg"),
            ],
            BaseTime.AddMinutes(1));

        Assert.Equal(3, comic.PageCount);
        Assert.Equal("001.jpg", comic.Pages[0].ResourceKey);
        Assert.Equal("002.jpg", comic.Pages[1].ResourceKey);
        Assert.Equal("003.jpg", comic.Pages[2].ResourceKey);

        Assert.Throws<DomainValidationException>(() =>
            comic.SetPages([new ComicPage(0, "a.jpg"), new ComicPage(2, "c.jpg")], BaseTime.AddMinutes(2)));
        Assert.Throws<DomainValidationException>(() =>
            comic.SetPages([new ComicPage(0, "a.jpg"), new ComicPage(0, "b.jpg")], BaseTime.AddMinutes(2)));
    }

    /// <summary>
    /// Verifies series assignment, validation, and removal on <see cref="ComicBook"/>.
    /// </summary>
    [Fact]
    public void AssignAndRemoveSeries_UpdatesAndValidatesSeriesFields()
    {
        var comic = CreateSampleComic();
        var seriesId = SeriesId.Create("series-1");

        comic.AssignToSeries(seriesId, volumeNumber: 1, issueNumber: " 1 ", readingOrder: 0, BaseTime.AddMinutes(1));
        Assert.Equal(seriesId, comic.SeriesId);
        Assert.Equal(1, comic.VolumeNumber);
        Assert.Equal("1", comic.IssueNumber);
        Assert.Equal(0, comic.ReadingOrder);

        Assert.Throws<DomainValidationException>(() =>
            comic.AssignToSeries(seriesId, volumeNumber: 0, issueNumber: "1", readingOrder: 0, BaseTime.AddMinutes(2)));
        Assert.Throws<DomainValidationException>(() =>
            comic.AssignToSeries(seriesId, volumeNumber: 1, issueNumber: "1", readingOrder: -1, BaseTime.AddMinutes(2)));

        comic.RemoveFromSeries(BaseTime.AddMinutes(3));
        Assert.Null(comic.SeriesId);
        Assert.Null(comic.VolumeNumber);
        Assert.Null(comic.IssueNumber);
        Assert.Null(comic.ReadingOrder);
    }

    /// <summary>
    /// Verifies favorite state transitions and idempotency.
    /// </summary>
    [Fact]
    public void FavoriteTransitions_UpdateStateAndTimestampOnlyWhenChanged()
    {
        var comic = CreateSampleComic();

        var firstUpdate = BaseTime.AddMinutes(5);
        comic.MarkAsFavorite(firstUpdate);
        Assert.True(comic.IsFavorite);
        Assert.Equal(firstUpdate, comic.UpdatedAt);

        comic.MarkAsFavorite(BaseTime.AddMinutes(10));
        Assert.Equal(firstUpdate, comic.UpdatedAt);

        var secondUpdate = BaseTime.AddMinutes(15);
        comic.UnmarkAsFavorite(secondUpdate);
        Assert.False(comic.IsFavorite);
        Assert.Equal(secondUpdate, comic.UpdatedAt);
    }

    /// <summary>
    /// Verifies reading progress updates, completion, and reset through <see cref="ComicBook"/> domain methods.
    /// </summary>
    [Fact]
    public void ReadingProgressMethods_UpdateComicBookProgress()
    {
        var comic = CreateSampleComic(declaredPageCount: 10);

        comic.UpdateReadingProgress(4, 0.75, BaseTime.AddMinutes(1));
        Assert.Equal(4, comic.ReadingProgress.CurrentPageIndex);
        Assert.Equal(50.0, comic.ReadingProgress.CompletionPercentage);

        comic.MarkAsCompleted(BaseTime.AddMinutes(2));
        Assert.True(comic.ReadingProgress.IsCompleted);
        Assert.Equal(100.0, comic.ReadingProgress.CompletionPercentage);

        comic.ResetReadingProgress(BaseTime.AddMinutes(3));
        Assert.False(comic.ReadingProgress.HasStarted);
        Assert.Equal(0.0, comic.ReadingProgress.CompletionPercentage);
    }

    /// <summary>
    /// Creates a sample valid <see cref="ComicBook"/> for test scenarios.
    /// </summary>
    /// <param name="declaredPageCount">The initial page count.</param>
    /// <returns>A configured <see cref="ComicBook"/> instance.</returns>
    private static ComicBook CreateSampleComic(int declaredPageCount = 0)
    {
        return new ComicBook(
            ComicId.Create("comic-1"),
            "  Watchmen #1  ",
            new ProviderContentReference("google-drive", "drive-file-1"),
            new ComicFileInfo("watchmen-01.cbz", ComicFormat.Cbz, 2048),
            BaseTime,
            declaredPageCount: declaredPageCount);
    }
}
