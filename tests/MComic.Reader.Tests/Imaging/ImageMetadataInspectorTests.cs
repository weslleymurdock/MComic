using MComic.Reader.Exceptions;
using MComic.Reader.Imaging;
using MComic.Reader.Models;
using MComic.Reader.Tests.TestHelpers;
using Xunit;

namespace MComic.Reader.Tests.Imaging;

/// <summary>
/// Unit tests verifying binary image header validation and metadata extraction for JPEG, PNG, and WebP.
/// </summary>
public sealed class ImageMetadataInspectorTests
{
    /// <summary>
    /// Inspector instance under test.
    /// </summary>
    private readonly ImageMetadataInspector _inspector = new();

    /// <summary>
    /// Verifies that a valid JPEG header yields format, dimensions, size, and restores stream position.
    /// </summary>
    [Fact]
    public async Task InspectAsync_ValidJpeg_ExtractsDimensionsAndResetsPosition()
    {
        var bytes = ReaderTestFixtures.CreateValidJpegBytes(1200, 1800);
        await using var stream = new MemoryStream(bytes);

        var metadata = await _inspector.InspectAsync(stream, bytes.Length, CancellationToken.None);

        Assert.Equal(ComicImageFormat.Jpeg, metadata.Format);
        Assert.Equal(1200, metadata.Width);
        Assert.Equal(1800, metadata.Height);
        Assert.Equal(bytes.Length, metadata.SizeBytes);
        Assert.Equal(0, stream.Position);
    }

    /// <summary>
    /// Verifies that a valid PNG header yields format, dimensions, and size.
    /// </summary>
    [Fact]
    public async Task InspectAsync_ValidPng_ExtractsDimensions()
    {
        var bytes = ReaderTestFixtures.CreateValidPngBytes(800, 1280);
        await using var stream = new MemoryStream(bytes);

        var metadata = await _inspector.InspectAsync(stream, null, CancellationToken.None);

        Assert.Equal(ComicImageFormat.Png, metadata.Format);
        Assert.Equal(800, metadata.Width);
        Assert.Equal(1280, metadata.Height);
        Assert.Equal(bytes.Length, metadata.SizeBytes);
    }

    /// <summary>
    /// Verifies that a valid WebP header yields format and dimensions.
    /// </summary>
    [Fact]
    public async Task InspectAsync_ValidWebP_ExtractsDimensions()
    {
        var bytes = ReaderTestFixtures.CreateValidWebPBytes(960, 1440);
        await using var stream = new MemoryStream(bytes);

        var metadata = await _inspector.InspectAsync(stream, bytes.Length, CancellationToken.None);

        Assert.Equal(ComicImageFormat.WebP, metadata.Format);
        Assert.Equal(960, metadata.Width);
        Assert.Equal(1440, metadata.Height);
    }

    /// <summary>
    /// Verifies that an empty stream is rejected with <see cref="InvalidComicImageException"/>.
    /// </summary>
    [Fact]
    public async Task InspectAsync_EmptyStream_ThrowsInvalidComicImageException()
    {
        await using var stream = new MemoryStream([]);

        await Assert.ThrowsAsync<InvalidComicImageException>(
            () => _inspector.InspectAsync(stream, 0, CancellationToken.None));
    }

    /// <summary>
    /// Verifies that invalid or unsupported binary headers (such as plain text or GIF) are rejected.
    /// </summary>
    [Theory]
    [InlineData("not-an-image")]
    [InlineData("GIF89a\x01\x00\x01\x00\x00\x00\x00")]
    [InlineData("BM\x36\x00\x00\x00\x00\x00\x00\x00\x36\x00")]
    public async Task InspectAsync_UnsupportedOrInvalidHeader_ThrowsInvalidComicImageException(string payload)
    {
        await using var stream = new MemoryStream(System.Text.Encoding.ASCII.GetBytes(payload));

        await Assert.ThrowsAsync<InvalidComicImageException>(
            () => _inspector.InspectAsync(stream, null, CancellationToken.None));
    }

    /// <summary>
    /// Verifies that truncated PNG and JPEG headers fail validation predictably.
    /// </summary>
    [Fact]
    public async Task InspectAsync_TruncatedImages_ThrowsInvalidComicImageException()
    {
        await using var truncatedPng = new MemoryStream([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00]);
        await Assert.ThrowsAsync<InvalidComicImageException>(
            () => _inspector.InspectAsync(truncatedPng, null, CancellationToken.None));

        await using var truncatedJpeg = new MemoryStream([0xFF, 0xD8, 0xFF, 0xC0, 0x00, 0x0B, 0x08]);
        await Assert.ThrowsAsync<InvalidComicImageException>(
            () => _inspector.InspectAsync(truncatedJpeg, null, CancellationToken.None));
    }

    /// <summary>
    /// Verifies that zero pixel dimensions in a PNG header are rejected.
    /// </summary>
    [Fact]
    public async Task InspectAsync_ZeroDimensions_ThrowsInvalidComicImageException()
    {
        var invalidPng = ReaderTestFixtures.CreateValidPngBytes(0, 100);
        await using var stream = new MemoryStream(invalidPng);

        await Assert.ThrowsAsync<InvalidComicImageException>(
            () => _inspector.InspectAsync(stream, invalidPng.Length, CancellationToken.None));
    }
}
