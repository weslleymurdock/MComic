using MComic.Reader.Ordering;
using Xunit;

namespace MComic.Reader.Tests.Ordering;

/// <summary>
/// Unit tests verifying deterministic, culture-invariant natural page ordering rules.
/// </summary>
public sealed class NaturalPageOrderComparerTests
{
    /// <summary>
    /// Comparer instance under test.
    /// </summary>
    private readonly NaturalPageOrderComparer _comparer = new();

    /// <summary>
    /// Verifies that numeric file names sort by numeric magnitude rather than naive alphabetical order.
    /// </summary>
    [Fact]
    public void Sort_NumericFileNames_OrdersByNumericValue()
    {
        string[] input = ["10.jpg", "2.jpg", "1.jpg", "20.jpg", "3.jpg"];

        var ordered = input.OrderBy(name => name, _comparer).ToArray();

        Assert.Equal(["1.jpg", "2.jpg", "3.jpg", "10.jpg", "20.jpg"], ordered);
    }

    /// <summary>
    /// Verifies that prefixed natural names and zero-padded file names sort deterministically.
    /// </summary>
    [Fact]
    public void Sort_ZeroPaddedAndNaturalNames_OrdersDeterministically()
    {
        string[] input = ["page10.jpg", "page002.jpg", "page01.jpg", "page1.jpg", "page2.jpg", "page100.jpg"];

        var ordered = input.OrderBy(name => name, _comparer).ToArray();

        Assert.Equal(["page1.jpg", "page01.jpg", "page2.jpg", "page002.jpg", "page10.jpg", "page100.jpg"], ordered);
    }

    /// <summary>
    /// Verifies that mixed image extensions and case-insensitive extensions do not break numeric ordering.
    /// </summary>
    [Fact]
    public void Sort_MixedAndCaseInsensitiveExtensions_PreservesNaturalOrderWithStableTieBreak()
    {
        string[] input = ["10.PNG", "2.jpeg", "1.png", "1.JPG", "3.webp"];

        var ordered = input.OrderBy(name => name, _comparer).ToArray();

        Assert.Equal(["1.JPG", "1.png", "2.jpeg", "3.webp", "10.PNG"], ordered);
    }

    /// <summary>
    /// Verifies that nested directory paths order segment by segment using natural ordering.
    /// </summary>
    [Fact]
    public void Sort_NestedArchivePaths_OrdersDirectoriesAndFilesNaturally()
    {
        string[] input =
        [
            "chapter10/1.jpg",
            "chapter2\\10.jpg",
            "chapter1/10.jpg",
            "chapter1/2.jpg",
            "chapter2/2.jpg",
            "chapter1/1.jpg",
        ];

        var ordered = input.OrderBy(name => name, _comparer).ToArray();

        Assert.Equal(
            [
                "chapter1/1.jpg",
                "chapter1/2.jpg",
                "chapter1/10.jpg",
                "chapter2/2.jpg",
                "chapter2\\10.jpg",
                "chapter10/1.jpg",
            ],
            ordered);
    }

    /// <summary>
    /// Verifies that identical stems differing only in case or extension produce a consistent total order.
    /// </summary>
    [Fact]
    public void Compare_TieBreaking_IsAntisymmetricAndDeterministic()
    {
        var forward = _comparer.Compare("Page1.jpg", "page1.jpg");
        var reverse = _comparer.Compare("page1.jpg", "Page1.jpg");

        Assert.NotEqual(0, forward);
        Assert.Equal(-Math.Sign(forward), Math.Sign(reverse));
    }
}
