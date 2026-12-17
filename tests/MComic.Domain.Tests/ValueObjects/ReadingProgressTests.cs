using MComic.Domain.Enums;
using MComic.Domain.Exceptions;
using MComic.Domain.ValueObjects;
using Xunit;

namespace MComic.Domain.Tests.ValueObjects;

/// <summary>
/// Verifies progress calculations, completion transitions, boundary checks, and empty comic handling in <see cref="ReadingProgress"/>.
/// </summary>
public sealed class ReadingProgressTests
{
    /// <summary>
    /// Fixed reference timestamp for deterministic tests.
    /// </summary>
    private static readonly DateTimeOffset BaseTime = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// Verifies that unread progress reports zero completion and not-started state.
    /// </summary>
    [Fact]
    public void CreateNotStarted_InitializesUnreadProgress()
    {
        var progress = ReadingProgress.CreateNotStarted(ComicId.Create("comic-1"), 20, BaseTime);

        Assert.Equal(0, progress.CurrentPageIndex);
        Assert.Equal(20, progress.TotalPages);
        Assert.Equal(0.0, progress.LastPosition);
        Assert.False(progress.HasStarted);
        Assert.False(progress.IsCompleted);
        Assert.Equal(0.0, progress.CompletionPercentage);
    }

    /// <summary>
    /// Verifies progress percentage calculation and automatic completion when reaching the final page.
    /// </summary>
    [Fact]
    public void UpdatePage_CalculatesProgress_AndCompletesOnLastPage()
    {
        var initial = ReadingProgress.CreateNotStarted(ComicId.Create("comic-1"), 4, BaseTime);

        var pageOne = initial.UpdatePage(0, 0.5, BaseTime.AddMinutes(1));
        Assert.True(pageOne.HasStarted);
        Assert.False(pageOne.IsCompleted);
        Assert.Equal(25.0, pageOne.CompletionPercentage);
        Assert.Equal(0.5, pageOne.LastPosition);

        var lastPage = pageOne.UpdatePage(3, 1.0, BaseTime.AddMinutes(5), ReadingDirection.RightToLeft);
        Assert.True(lastPage.IsCompleted);
        Assert.Equal(100.0, lastPage.CompletionPercentage);
        Assert.Equal(ReadingDirection.RightToLeft, lastPage.ReadingDirection);
    }

    /// <summary>
    /// Verifies that <see cref="ReadingProgress.MarkCompleted"/> and <see cref="ReadingProgress.Reset"/> transition state cleanly.
    /// </summary>
    [Fact]
    public void MarkCompleted_AndReset_TransitionStateCorrectly()
    {
        var progress = ReadingProgress.CreateNotStarted(ComicId.Create("comic-1"), 10, BaseTime, ReadingDirection.Vertical);

        var completed = progress.MarkCompleted(BaseTime.AddMinutes(2));
        Assert.True(completed.IsCompleted);
        Assert.True(completed.HasStarted);
        Assert.Equal(9, completed.CurrentPageIndex);
        Assert.Equal(1.0, completed.LastPosition);
        Assert.Equal(100.0, completed.CompletionPercentage);

        var reset = completed.Reset(BaseTime.AddMinutes(3));
        Assert.False(reset.IsCompleted);
        Assert.False(reset.HasStarted);
        Assert.Equal(0, reset.CurrentPageIndex);
        Assert.Equal(0.0, reset.CompletionPercentage);
        Assert.Equal(ReadingDirection.Vertical, reset.ReadingDirection);
    }

    /// <summary>
    /// Verifies safe handling of empty comics with zero pages.
    /// </summary>
    [Fact]
    public void EmptyComic_HandlesZeroPagesSafely_AndRejectsInvalidTransitions()
    {
        var empty = ReadingProgress.CreateNotStarted(ComicId.Create("empty-comic"), 0, BaseTime);

        Assert.Equal(0, empty.TotalPages);
        Assert.Equal(0, empty.CurrentPageIndex);
        Assert.False(empty.HasStarted);
        Assert.False(empty.IsCompleted);
        Assert.Equal(0.0, empty.CompletionPercentage);

        Assert.Throws<DomainValidationException>(() => empty.UpdatePage(0, 0.0, BaseTime.AddMinutes(1)));
        Assert.Throws<DomainValidationException>(() => empty.MarkCompleted(BaseTime.AddMinutes(1)));
    }

    /// <summary>
    /// Verifies that out-of-range page indexes, invalid positions, and inconsistent completion flags are rejected.
    /// </summary>
    [Fact]
    public void InvalidStates_ThrowDomainValidationException()
    {
        var id = ComicId.Create("comic-1");
        var progress = ReadingProgress.CreateNotStarted(id, 5, BaseTime);

        Assert.Throws<DomainValidationException>(() => progress.UpdatePage(-1, 0.0, BaseTime));
        Assert.Throws<DomainValidationException>(() => progress.UpdatePage(5, 0.0, BaseTime));
        Assert.Throws<DomainValidationException>(() => progress.UpdatePage(0, -0.1, BaseTime));
        Assert.Throws<DomainValidationException>(() => progress.UpdatePage(0, 1.1, BaseTime));
        Assert.Throws<DomainValidationException>(() => progress.UpdatePage(0, double.NaN, BaseTime));
        Assert.Throws<DomainValidationException>(() => progress.UpdatePage(0, double.PositiveInfinity, BaseTime));

        Assert.Throws<DomainValidationException>(() =>
            new ReadingProgress(id, -1, 0, 0.0, ReadingDirection.LeftToRight, false, false, BaseTime));
        Assert.Throws<DomainValidationException>(() =>
            new ReadingProgress(id, 5, 0, 0.0, ReadingDirection.LeftToRight, isCompleted: true, hasStarted: false, BaseTime));
        Assert.Throws<DomainValidationException>(() =>
            new ReadingProgress(id, 0, 0, 0.0, ReadingDirection.LeftToRight, isCompleted: true, hasStarted: false, BaseTime));
    }

    /// <summary>
    /// Verifies that changing total page count clamps the current page index safely.
    /// </summary>
    [Fact]
    public void WithTotalPages_ClampsCurrentPageAndResetsWhenZero()
    {
        var progress = ReadingProgress.CreateNotStarted(ComicId.Create("comic-1"), 10, BaseTime)
            .UpdatePage(8, 0.4, BaseTime.AddMinutes(1));

        var shrunk = progress.WithTotalPages(5, BaseTime.AddMinutes(2));
        Assert.Equal(5, shrunk.TotalPages);
        Assert.Equal(4, shrunk.CurrentPageIndex);

        var cleared = shrunk.WithTotalPages(0, BaseTime.AddMinutes(3));
        Assert.Equal(0, cleared.TotalPages);
        Assert.Equal(0, cleared.CurrentPageIndex);
        Assert.False(cleared.HasStarted);
        Assert.False(cleared.IsCompleted);
    }
}
