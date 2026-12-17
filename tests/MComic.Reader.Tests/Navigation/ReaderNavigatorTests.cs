using MComic.Domain.Enums;
using MComic.Reader.Models;
using MComic.Reader.Navigation;
using Xunit;

namespace MComic.Reader.Tests.Navigation;

/// <summary>
/// Unit tests verifying UI-independent reader navigation, boundary rules, empty comics, and reading direction/mode state.
/// </summary>
public sealed class ReaderNavigatorTests
{
    /// <summary>
    /// Verifies forward, backward, first, last, and non-wrapping boundary navigation on a multi-page comic.
    /// </summary>
    [Fact]
    public void Navigation_MultiPageComic_RespectsBoundariesWithoutWrapping()
    {
        var navigator = new ReaderNavigator(pageCount: 3);

        Assert.Equal(0, navigator.CurrentState.CurrentPageIndex);
        Assert.True(navigator.CurrentState.IsFirstPage);
        Assert.False(navigator.CurrentState.CanMovePrevious);
        Assert.True(navigator.CurrentState.CanMoveNext);
        Assert.False(navigator.MovePrevious());
        Assert.Equal(0, navigator.CurrentState.CurrentPageIndex);

        Assert.True(navigator.MoveNext());
        Assert.Equal(1, navigator.CurrentState.CurrentPageIndex);
        Assert.True(navigator.CurrentState.CanMovePrevious);
        Assert.True(navigator.CurrentState.CanMoveNext);
        Assert.False(navigator.CurrentState.IsCompleted);

        Assert.True(navigator.MoveLast());
        Assert.Equal(2, navigator.CurrentState.CurrentPageIndex);
        Assert.True(navigator.CurrentState.IsLastPage);
        Assert.True(navigator.CurrentState.IsCompleted);
        Assert.False(navigator.CurrentState.CanMoveNext);
        Assert.False(navigator.MoveNext());
        Assert.Equal(2, navigator.CurrentState.CurrentPageIndex);

        Assert.True(navigator.MoveFirst());
        Assert.Equal(0, navigator.CurrentState.CurrentPageIndex);
        Assert.False(navigator.CurrentState.IsCompleted);
    }

    /// <summary>
    /// Verifies direct page navigation and out-of-range index validation.
    /// </summary>
    [Fact]
    public void MoveToPage_ValidAndInvalidIndexes_BehavesPredictably()
    {
        var navigator = new ReaderNavigator(pageCount: 5);

        Assert.True(navigator.MoveToPage(3));
        Assert.Equal(3, navigator.CurrentState.CurrentPageIndex);
        Assert.False(navigator.MoveToPage(3));

        Assert.Throws<ArgumentOutOfRangeException>(() => navigator.MoveToPage(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => navigator.MoveToPage(5));
    }

    /// <summary>
    /// Verifies empty comic navigation semantics.
    /// </summary>
    [Fact]
    public void Navigation_EmptyComic_HandlesSafelyWithoutCrashing()
    {
        var navigator = new ReaderNavigator(pageCount: 0);

        Assert.False(navigator.CurrentState.HasPages);
        Assert.Equal(0, navigator.CurrentState.CurrentPageIndex);
        Assert.False(navigator.CurrentState.CanMovePrevious);
        Assert.False(navigator.CurrentState.CanMoveNext);
        Assert.False(navigator.MoveFirst());
        Assert.False(navigator.MoveLast());
        Assert.False(navigator.MoveNext());
        Assert.False(navigator.MovePrevious());
        Assert.Throws<ArgumentOutOfRangeException>(() => navigator.MoveToPage(0));
    }

    /// <summary>
    /// Verifies changing reading direction and reading mode preserves the current page index.
    /// </summary>
    [Fact]
    public void SetDirectionAndMode_PreservesCurrentPageIndex()
    {
        var navigator = new ReaderNavigator(pageCount: 4, initialPageIndex: 2);

        Assert.True(navigator.SetReadingDirection(ReadingDirection.RightToLeft));
        Assert.Equal(ReadingDirection.RightToLeft, navigator.CurrentState.ReadingDirection);
        Assert.Equal(2, navigator.CurrentState.CurrentPageIndex);

        Assert.True(navigator.SetReadingDirection(ReadingDirection.Vertical));
        Assert.Equal(ReadingDirection.Vertical, navigator.CurrentState.ReadingDirection);
        Assert.Equal(2, navigator.CurrentState.CurrentPageIndex);

        Assert.True(navigator.SetReadingMode(ReadingMode.Vertical));
        Assert.Equal(ReadingMode.Vertical, navigator.CurrentState.ReadingMode);
        Assert.Equal(2, navigator.CurrentState.CurrentPageIndex);

        Assert.True(navigator.SetReadingMode(ReadingMode.Horizontal));
        Assert.Equal(ReadingMode.Horizontal, navigator.CurrentState.ReadingMode);
        Assert.Equal(2, navigator.CurrentState.CurrentPageIndex);
    }
}
