using MComic.Reader.Exceptions;
using MComic.Reader.Models;
using MComic.Reader.Sessions;
using MComic.Reader.Tests.TestHelpers;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace MComic.Reader.Tests.Sources;

/// <summary>
/// Integration tests for CBZ archive inspection, safety limits, natural ordering, and on-demand page loading.
/// </summary>
public sealed class CbzArchiveInspectionTests
{
    /// <summary>
    /// Verifies that a valid CBZ archive with mixed extensions, nested directories, and metadata files
    /// is inspected without extracting all pages, orders pages naturally, selects cover, and loads pages on demand.
    /// </summary>
    [Fact]
    public async Task OpenLocalCbzAsync_ValidArchiveWithMetadataAndNestedDirs_OrdersAndLoadsOnDemand()
    {
        using var scope = new ReaderTempTestScope();
        var cbzPath = Path.Combine(scope.WorkspaceDirectory, "issue-01.cbz");

        ReaderTestFixtures.CreateZipFile(cbzPath,
        [
            ("__MACOSX/._1.jpg", [0x00, 0x01, 0x02]),
            (".DS_Store", [0x00]),
            ("Thumbs.db", [0x00]),
            ("ComicInfo.xml", System.Text.Encoding.UTF8.GetBytes("<ComicInfo />")),
            ("chapter1/10.PNG", ReaderTestFixtures.CreateValidPngBytes(900, 1400)),
            ("chapter1/2.jpeg", ReaderTestFixtures.CreateValidJpegBytes(800, 1200)),
            ("chapter1/1.jpg", ReaderTestFixtures.CreateValidJpegBytes(700, 1100)),
            ("chapter2/1.webp", ReaderTestFixtures.CreateValidWebPBytes(850, 1300)),
        ]);

        await using var provider = scope.BuildServiceProvider(configureReader: o => o.PrefetchAheadCount = 0);
        var readerService = provider.GetRequiredService<IComicReaderService>();

        await using var session = await readerService.OpenLocalCbzAsync(cbzPath, cancellationToken: CancellationToken.None);

        Assert.Equal(4, session.Pages.Count);
        Assert.Equal(
            ["chapter1/1.jpg", "chapter1/2.jpeg", "chapter1/10.PNG", "chapter2/1.webp"],
            session.Pages.Select(p => p.ResourceKey).ToArray());
        Assert.NotNull(session.CoverCandidate);
        Assert.Equal("chapter1/1.jpg", session.CoverCandidate!.ResourceKey);

        await using var page2 = await session.LoadPageAsync(2, CancellationToken.None);
        Assert.Equal(ComicImageFormat.Png, page2.Metadata.Format);
        Assert.Equal(900, page2.Metadata.Width);
        Assert.Equal(1400, page2.Metadata.Height);
        Assert.True(page2.Content.Length > 0);
    }

    /// <summary>
    /// Verifies that an empty CBZ archive opens safely with zero pages.
    /// </summary>
    [Fact]
    public async Task OpenLocalCbzAsync_EmptyArchive_ReturnsZeroPages()
    {
        using var scope = new ReaderTempTestScope();
        var cbzPath = Path.Combine(scope.WorkspaceDirectory, "empty.cbz");
        ReaderTestFixtures.CreateZipFile(cbzPath, []);

        await using var provider = scope.BuildServiceProvider();
        var readerService = provider.GetRequiredService<IComicReaderService>();

        await using var session = await readerService.OpenLocalCbzAsync(cbzPath, cancellationToken: CancellationToken.None);

        Assert.Empty(session.Pages);
        Assert.Null(session.CoverCandidate);
        Assert.Null(session.GetCurrentPage());
        Assert.False(session.NavigationState.HasPages);
    }

    /// <summary>
    /// Verifies that a CBZ archive containing only non-image files reports zero readable pages.
    /// </summary>
    [Fact]
    public async Task OpenLocalCbzAsync_ArchiveWithNoSupportedImages_ReturnsZeroPages()
    {
        using var scope = new ReaderTempTestScope();
        var cbzPath = Path.Combine(scope.WorkspaceDirectory, "no-images.cbz");
        ReaderTestFixtures.CreateZipFile(cbzPath,
        [
            ("ComicInfo.xml", System.Text.Encoding.UTF8.GetBytes("<ComicInfo />")),
            ("notes.txt", System.Text.Encoding.UTF8.GetBytes("hello")),
            ("legacy.bmp", [0x42, 0x4D, 0x00, 0x00]),
        ]);

        await using var provider = scope.BuildServiceProvider();
        var readerService = provider.GetRequiredService<IComicReaderService>();

        await using var session = await readerService.OpenLocalCbzAsync(cbzPath, cancellationToken: CancellationToken.None);

        Assert.Empty(session.Pages);
    }

    /// <summary>
    /// Verifies that a corrupt non-ZIP file throws <see cref="CorruptArchiveException"/>.
    /// </summary>
    [Fact]
    public async Task OpenLocalCbzAsync_CorruptArchive_ThrowsCorruptArchiveException()
    {
        using var scope = new ReaderTempTestScope();
        var cbzPath = Path.Combine(scope.WorkspaceDirectory, "corrupt.cbz");
        await File.WriteAllBytesAsync(cbzPath, [0x01, 0x02, 0x03, 0x04, 0x05], TestContext.Current.CancellationToken);

        await using var provider = scope.BuildServiceProvider();
        var readerService = provider.GetRequiredService<IComicReaderService>();

        await Assert.ThrowsAsync<CorruptArchiveException>(
            () => readerService.OpenLocalCbzAsync(cbzPath, cancellationToken: CancellationToken.None));
    }

    /// <summary>
    /// Verifies that archive entries containing path traversal or rooted paths are rejected.
    /// </summary>
    [Theory]
    [InlineData("../escape.jpg")]
    [InlineData("chapter1/../../escape.jpg")]
    [InlineData("/rooted/page1.jpg")]
    [InlineData("C:\\windows\\page1.jpg")]
    public async Task OpenLocalCbzAsync_InvalidEntryPaths_ThrowsCorruptArchiveException(string maliciousEntryName)
    {
        using var scope = new ReaderTempTestScope();
        var cbzPath = Path.Combine(scope.WorkspaceDirectory, "malicious.cbz");
        ReaderTestFixtures.CreateZipFile(cbzPath,
        [
            (maliciousEntryName, ReaderTestFixtures.CreateValidJpegBytes(100, 100)),
        ]);

        await using var provider = scope.BuildServiceProvider();
        var readerService = provider.GetRequiredService<IComicReaderService>();

        await Assert.ThrowsAsync<CorruptArchiveException>(
            () => readerService.OpenLocalCbzAsync(cbzPath, cancellationToken: CancellationToken.None));
    }

    /// <summary>
    /// Verifies that archives exceeding <see cref="ReaderOptions.MaxArchiveEntries"/> are rejected.
    /// </summary>
    [Fact]
    public async Task OpenLocalCbzAsync_ExcessiveEntryCount_ThrowsCorruptArchiveException()
    {
        using var scope = new ReaderTempTestScope();
        var cbzPath = Path.Combine(scope.WorkspaceDirectory, "many-entries.cbz");
        var img = ReaderTestFixtures.CreateValidPngBytes(10, 10);
        ReaderTestFixtures.CreateZipFile(cbzPath,
        [
            ("1.png", img),
            ("2.png", img),
            ("3.png", img),
            ("4.png", img),
        ]);

        await using var provider = scope.BuildServiceProvider(configureReader: o => o.MaxArchiveEntries = 3);
        var readerService = provider.GetRequiredService<IComicReaderService>();

        await Assert.ThrowsAsync<CorruptArchiveException>(
            () => readerService.OpenLocalCbzAsync(cbzPath, cancellationToken: CancellationToken.None));
    }

    /// <summary>
    /// Verifies that archives with an entry exceeding <see cref="ReaderOptions.MaxEntryUncompressedSizeBytes"/> are rejected.
    /// </summary>
    [Fact]
    public async Task OpenLocalCbzAsync_OversizedEntry_ThrowsCorruptArchiveException()
    {
        using var scope = new ReaderTempTestScope();
        var cbzPath = Path.Combine(scope.WorkspaceDirectory, "oversized.cbz");
        var oversized = new byte[2048];
        var header = ReaderTestFixtures.CreateValidPngBytes(100, 100);
        Buffer.BlockCopy(header, 0, oversized, 0, header.Length);

        ReaderTestFixtures.CreateZipFile(cbzPath, [("1.png", oversized)]);

        await using var provider = scope.BuildServiceProvider(
            configureReader: o => o.MaxEntryUncompressedSizeBytes = 1024);
        var readerService = provider.GetRequiredService<IComicReaderService>();

        await Assert.ThrowsAsync<CorruptArchiveException>(
            () => readerService.OpenLocalCbzAsync(cbzPath, cancellationToken: CancellationToken.None));
    }
}
