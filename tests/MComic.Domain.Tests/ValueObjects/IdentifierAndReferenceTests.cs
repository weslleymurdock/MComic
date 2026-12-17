using MComic.Domain.Enums;
using MComic.Domain.Exceptions;
using MComic.Domain.ValueObjects;
using Xunit;

namespace MComic.Domain.Tests.ValueObjects;

/// <summary>
/// Verifies validation and behavior of domain identifiers, content references, formats, and file info value objects.
/// </summary>
public sealed class IdentifierAndReferenceTests
{
    /// <summary>
    /// Verifies that strongly-typed identifiers trim whitespace and reject blank inputs.
    /// </summary>
    [Fact]
    public void Identifiers_TrimValidValues_AndRejectBlankValues()
    {
        var comicId = ComicId.Create("  comic-1  ");
        var seriesId = SeriesId.Create("  series-1  ");
        var collectionId = CollectionId.Create("  col-1  ");

        Assert.Equal("comic-1", comicId.Value);
        Assert.Equal("series-1", seriesId.Value);
        Assert.Equal("col-1", collectionId.Value);

        Assert.False(string.IsNullOrWhiteSpace(ComicId.NewId().Value));
        Assert.False(string.IsNullOrWhiteSpace(SeriesId.NewId().Value));
        Assert.False(string.IsNullOrWhiteSpace(CollectionId.NewId().Value));

        Assert.Throws<DomainValidationException>(() => ComicId.Create(""));
        Assert.Throws<DomainValidationException>(() => ComicId.Create("   "));
        Assert.Throws<DomainValidationException>(() => SeriesId.Create(""));
        Assert.Throws<DomainValidationException>(() => CollectionId.Create(" "));
    }

    /// <summary>
    /// Verifies that <see cref="ProviderContentReference"/> validates provider ID, resource ID, and URI absoluteness.
    /// </summary>
    [Fact]
    public void ProviderContentReference_ValidatesInputs()
    {
        var uri = new Uri("https://example.com/folders/123");
        var reference = new ProviderContentReference(" google-drive ", " file-abc ", uri);

        Assert.Equal("google-drive", reference.ProviderId);
        Assert.Equal("file-abc", reference.ResourceId);
        Assert.Equal(uri, reference.SourceUri);

        Assert.Throws<DomainValidationException>(() => new ProviderContentReference("", "file-abc"));
        Assert.Throws<DomainValidationException>(() => new ProviderContentReference("google-drive", " "));
        Assert.Throws<DomainValidationException>(() =>
            new ProviderContentReference("google-drive", "file-abc", new Uri("/relative/path", UriKind.Relative)));
    }

    /// <summary>
    /// Verifies that <see cref="ComicFormatResolver"/> resolves supported extensions and rejects unsupported formats.
    /// </summary>
    /// <param name="fileName">The file name to test.</param>
    /// <param name="expectedFormat">The expected resolved format.</param>
    [Theory]
    [InlineData("issue01.cbz", ComicFormat.Cbz)]
    [InlineData("issue02.CBR", ComicFormat.Cbr)]
    [InlineData("archive.cb7", ComicFormat.Cb7)]
    [InlineData("archive.cbt", ComicFormat.Cbt)]
    [InlineData("book.pdf", ComicFormat.Pdf)]
    [InlineData("notes.txt", ComicFormat.Unknown)]
    [InlineData("", ComicFormat.Unknown)]
    [InlineData(null, ComicFormat.Unknown)]
    public void ComicFormatResolver_ResolvesExtensions(string? fileName, ComicFormat expectedFormat)
    {
        var actual = ComicFormatResolver.FromFileExtension(fileName);
        Assert.Equal(expectedFormat, actual);
    }

    /// <summary>
    /// Verifies that <see cref="ComicFormatResolver.EnsureSupported"/> rejects <see cref="ComicFormat.Unknown"/> and undefined enum values.
    /// </summary>
    [Fact]
    public void ComicFormatResolver_RejectsUnsupportedFormats()
    {
        Assert.True(ComicFormatResolver.IsSupported(ComicFormat.Cbz));
        Assert.True(ComicFormatResolver.IsSupported(ComicFormat.ImageFolder));
        Assert.False(ComicFormatResolver.IsSupported(ComicFormat.Unknown));
        Assert.False(ComicFormatResolver.IsSupported((ComicFormat)999));

        Assert.Throws<DomainValidationException>(() => ComicFormatResolver.EnsureSupported(ComicFormat.Unknown));
        Assert.Throws<DomainValidationException>(() => ComicFormatResolver.EnsureSupported((ComicFormat)999));
    }

    /// <summary>
    /// Verifies that <see cref="ComicFileInfo"/> enforces safe file names, supported formats, and non-negative sizes.
    /// </summary>
    [Fact]
    public void ComicFileInfo_EnforcesInvariants()
    {
        var info = new ComicFileInfo("issue-01.cbz", ComicFormat.Cbz, 1024, "application/vnd.comicbook+zip", "sha256:abc");

        Assert.Equal("issue-01.cbz", info.FileName);
        Assert.Equal(ComicFormat.Cbz, info.Format);
        Assert.Equal(1024, info.FileSizeBytes);
        Assert.Equal("application/vnd.comicbook+zip", info.ContentType);
        Assert.Equal("sha256:abc", info.Checksum);

        Assert.Throws<DomainValidationException>(() => new ComicFileInfo("", ComicFormat.Cbz));
        Assert.Throws<DomainValidationException>(() => new ComicFileInfo("../secret.cbz", ComicFormat.Cbz));
        Assert.Throws<DomainValidationException>(() => new ComicFileInfo("dir/file.cbz", ComicFormat.Cbz));
        Assert.Throws<DomainValidationException>(() => new ComicFileInfo(@"dir\file.cbz", ComicFormat.Cbz));
        Assert.Throws<DomainValidationException>(() => new ComicFileInfo("issue.cbz", ComicFormat.Unknown));
        Assert.Throws<DomainValidationException>(() => new ComicFileInfo("issue.cbz", ComicFormat.Cbz, -1));
    }
}
