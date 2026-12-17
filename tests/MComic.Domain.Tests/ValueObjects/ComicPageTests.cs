using MComic.Domain.Exceptions;
using MComic.Domain.ValueObjects;
using Xunit;

namespace MComic.Domain.Tests.ValueObjects;

/// <summary>
/// Verifies validation and construction rules of <see cref="ComicPage"/>.
/// </summary>
public sealed class ComicPageTests
{
    /// <summary>
    /// Verifies that a valid <see cref="ComicPage"/> normalizes its resource key and retains optional dimensions and reference.
    /// </summary>
    [Fact]
    public void ComicPage_ValidInputs_CreatesPage()
    {
        var extRef = new ProviderContentReference("google-drive", "img-001");
        var page = new ComicPage(0, "  page_001.jpg  ", 1200, 1800, extRef);

        Assert.Equal(0, page.Index);
        Assert.Equal("page_001.jpg", page.ResourceKey);
        Assert.Equal(1200, page.Width);
        Assert.Equal(1800, page.Height);
        Assert.Equal(extRef, page.ExternalReference);
    }

    /// <summary>
    /// Verifies that negative indexes, blank resource keys, and non-positive dimensions are rejected.
    /// </summary>
    [Fact]
    public void ComicPage_InvalidInputs_ThrowsDomainValidationException()
    {
        Assert.Throws<DomainValidationException>(() => new ComicPage(-1, "page_001.jpg"));
        Assert.Throws<DomainValidationException>(() => new ComicPage(0, ""));
        Assert.Throws<DomainValidationException>(() => new ComicPage(0, "   "));
        Assert.Throws<DomainValidationException>(() => new ComicPage(0, "page.jpg", Width: 0));
        Assert.Throws<DomainValidationException>(() => new ComicPage(0, "page.jpg", Width: -10));
        Assert.Throws<DomainValidationException>(() => new ComicPage(0, "page.jpg", Height: 0));
        Assert.Throws<DomainValidationException>(() => new ComicPage(0, "page.jpg", Height: -5));
    }
}
