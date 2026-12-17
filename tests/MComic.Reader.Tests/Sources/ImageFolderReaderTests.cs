using MComic.Application.Abstractions.Persistence;
using MComic.Application.Abstractions.Providers;
using MComic.Application.Abstractions.Reader;
using MComic.Application.Abstractions.Storage;
using MComic.Application.Exceptions;
using MComic.Domain.Entities;
using MComic.Domain.Enums;
using MComic.Domain.ValueObjects;
using MComic.Reader.Models;
using MComic.Reader.Sessions;
using MComic.Reader.Tests.TestHelpers;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace MComic.Reader.Tests.Sources;

/// <summary>
/// Integration tests for local image folders, provider-backed image folders, downloaded <c>.mcomic</c> packages,
/// missing pages, and offline reading.
/// </summary>
public sealed class ImageFolderReaderTests
{
    /// <summary>
    /// Verifies that a local directory of images is enumerated in deterministic natural order and loaded on demand.
    /// </summary>
    [Fact]
    public async Task OpenLocalImageFolderAsync_ValidDirectory_OrdersAndLoadsPages()
    {
        using var scope = new ReaderTempTestScope();
        var folderPath = Path.Combine(scope.WorkspaceDirectory, "MyFolderComic");
        Directory.CreateDirectory(folderPath);

        var ct = TestContext.Current.CancellationToken;
        await File.WriteAllBytesAsync(Path.Combine(folderPath, "10.png"), ReaderTestFixtures.CreateValidPngBytes(600, 900), ct);
        await File.WriteAllBytesAsync(Path.Combine(folderPath, "2.jpg"), ReaderTestFixtures.CreateValidJpegBytes(500, 800), ct);
        await File.WriteAllBytesAsync(Path.Combine(folderPath, "cover.jpg"), ReaderTestFixtures.CreateValidJpegBytes(400, 600), ct);
        await File.WriteAllBytesAsync(Path.Combine(folderPath, "1.jpg"), ReaderTestFixtures.CreateValidJpegBytes(500, 750), ct);
        await File.WriteAllTextAsync(Path.Combine(folderPath, "readme.txt"), "ignored", ct);

        await using var provider = scope.BuildServiceProvider();
        var readerService = provider.GetRequiredService<IComicReaderService>();

        await using var session = await readerService.OpenLocalImageFolderAsync(folderPath, cancellationToken: CancellationToken.None);

        Assert.Equal(ComicFormat.ImageFolder, session.GetSessionInfo().Format);
        Assert.Equal(4, session.Pages.Count);
        Assert.Equal(["1.jpg", "2.jpg", "10.png", "cover.jpg"], session.Pages.Select(p => p.FileName).ToArray());
        Assert.Equal("cover.jpg", session.CoverCandidate?.FileName);

        await using var page = await session.LoadPageAsync(2, CancellationToken.None);
        Assert.Equal(ComicImageFormat.Png, page.Metadata.Format);
        Assert.Equal(600, page.Metadata.Width);
        Assert.Equal(900, page.Metadata.Height);
    }

    /// <summary>
    /// Verifies that a missing image file in a local folder throws <see cref="NotFoundException"/> when loaded.
    /// </summary>
    [Fact]
    public async Task OpenLocalImageFolderAsync_PageDeletedAfterOpen_ThrowsNotFoundException()
    {
        using var scope = new ReaderTempTestScope();
        var folderPath = Path.Combine(scope.WorkspaceDirectory, "MissingPageFolder");
        Directory.CreateDirectory(folderPath);
        var pagePath = Path.Combine(folderPath, "1.png");
        await File.WriteAllBytesAsync(pagePath, ReaderTestFixtures.CreateValidPngBytes(300, 400), TestContext.Current.CancellationToken);

        await using var provider = scope.BuildServiceProvider(configureReader: o => o.PrefetchAheadCount = 0);
        var readerService = provider.GetRequiredService<IComicReaderService>();

        await using var session = await readerService.OpenLocalImageFolderAsync(folderPath, cancellationToken: CancellationToken.None);

        File.Delete(pagePath);

        await Assert.ThrowsAsync<NotFoundException>(
            () => session.LoadPageAsync(0, CancellationToken.None));
    }

    /// <summary>
    /// Verifies that provider-backed <see cref="ComicFormat.ImageFolder"/> comics load pages on demand via <see cref="IComicStorageProvider"/>.
    /// </summary>
    [Fact]
    public async Task OpenComicAsync_ProviderBackedImageFolder_LoadsPagesOnDemand()
    {
        using var scope = new ReaderTempTestScope();
        var storageProvider = Substitute.For<IComicStorageProvider>();
        storageProvider.ProviderId.Returns("test-provider");

        var page1Bytes = ReaderTestFixtures.CreateValidJpegBytes(700, 1000);
        var page2Bytes = ReaderTestFixtures.CreateValidPngBytes(720, 1080);

        storageProvider.OpenReadAsync(
                Arg.Is<ProviderContentReference>(r => r.ResourceId == "img-1"),
                Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult<Stream>(new MemoryStream(page1Bytes)));
        storageProvider.OpenReadAsync(
                Arg.Is<ProviderContentReference>(r => r.ResourceId == "img-2"),
                Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult<Stream>(new MemoryStream(page2Bytes)));

        await using var serviceProvider = scope.BuildServiceProvider(
            configureReader: o => o.PrefetchAheadCount = 0,
            configureServices: services => services.AddSingleton(storageProvider));

        var libraryRepository = serviceProvider.GetRequiredService<IComicLibraryRepository>();
        var now = new DateTimeOffset(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);
        var comicId = ComicId.Create("test-provider:folder-1");
        var comic = new ComicBook(
            comicId,
            "Cloud Folder Comic",
            new ProviderContentReference("test-provider", "folder-1"),
            new ComicFileInfo("Cloud Folder Comic", ComicFormat.ImageFolder),
            now);

        comic.SetPages(
            [
                new ComicPage(0, "10.png", ExternalReference: new ProviderContentReference("test-provider", "img-2")),
                new ComicPage(1, "2.jpg", ExternalReference: new ProviderContentReference("test-provider", "img-1")),
            ],
            now);

        await libraryRepository.SaveComicAsync(comic, CancellationToken.None);

        var readerService = serviceProvider.GetRequiredService<IComicReaderService>();
        await using var session = await readerService.OpenComicAsync(comicId, CancellationToken.None);

        // Naturally ordered: 2.jpg before 10.png
        Assert.Equal(["2.jpg", "10.png"], session.Pages.Select(p => p.ResourceKey).ToArray());

        // On-demand: provider should NOT have been called yet before LoadPageAsync.
        await storageProvider.DidNotReceive().OpenReadAsync(Arg.Any<ProviderContentReference>(), Arg.Any<CancellationToken>());

        await using var firstPage = await session.LoadPageAsync(0, CancellationToken.None);
        Assert.Equal(ComicImageFormat.Jpeg, firstPage.Metadata.Format);
        Assert.Equal(700, firstPage.Metadata.Width);

        await storageProvider.Received(1).OpenReadAsync(
            Arg.Is<ProviderContentReference>(r => r.ResourceId == "img-1"),
            Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// Verifies that downloaded <c>.mcomic</c> ImageFolder content persisted via Stage 3 <see cref="ILocalComicStorage"/>
    /// can be read completely offline without touching any remote provider.
    /// </summary>
    [Fact]
    public async Task OpenComicAsync_DownloadedMComicImageFolder_ReadsOfflineWithoutProvider()
    {
        using var scope = new ReaderTempTestScope();
        var failingProvider = Substitute.For<IComicStorageProvider>();
        failingProvider.ProviderId.Returns("offline-provider");
        failingProvider.OpenReadAsync(Arg.Any<ProviderContentReference>(), Arg.Any<CancellationToken>())
            .Returns<Task<Stream>>(_ => throw new InvalidOperationException("Network should not be used for offline content."));

        await using var serviceProvider = scope.BuildServiceProvider(
            configureReader: o => o.PrefetchAheadCount = 0,
            configureServices: services => services.AddSingleton(failingProvider));

        var libraryRepository = serviceProvider.GetRequiredService<IComicLibraryRepository>();
        var localStorage = serviceProvider.GetRequiredService<ILocalComicStorage>();

        var now = new DateTimeOffset(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);
        var comicId = ComicId.Create("offline-provider:folder-42");
        var fileInfo = new ComicFileInfo("OfflineFolder", ComicFormat.ImageFolder);
        var comic = new ComicBook(
            comicId,
            "Offline Folder Issue",
            new ProviderContentReference("offline-provider", "folder-42"),
            fileInfo,
            now);

        await libraryRepository.SaveComicAsync(comic, CancellationToken.None);

        await using var mcomicPackage = ReaderTestFixtures.CreateZipStream(
        [
            ("page2.png", ReaderTestFixtures.CreateValidPngBytes(640, 960)),
            ("page1.jpg", ReaderTestFixtures.CreateValidJpegBytes(600, 900)),
        ]);

        var stored = await localStorage.SaveContentAsync(comicId, fileInfo, mcomicPackage, CancellationToken.None);
        Assert.EndsWith(".mcomic", stored.RelativePath, StringComparison.OrdinalIgnoreCase);

        var readerService = serviceProvider.GetRequiredService<IComicReaderService>();
        await using var session = await readerService.OpenComicAsync(comicId, CancellationToken.None);

        Assert.Equal(ComicFormat.ImageFolder, session.GetSessionInfo().Format);
        Assert.Equal(["page1.jpg", "page2.png"], session.Pages.Select(p => p.ResourceKey).ToArray());

        await using var page0 = await session.LoadPageAsync(0, CancellationToken.None);
        Assert.Equal(ComicImageFormat.Jpeg, page0.Metadata.Format);
        Assert.Equal(600, page0.Metadata.Width);

        // Also verify IReaderContentProvider works offline against the same comic.
        var contentProvider = serviceProvider.GetRequiredService<IReaderContentProvider>();
        var pages = await contentProvider.GetPagesAsync(comicId, CancellationToken.None);
        Assert.Equal(2, pages.Count);
        await using var pageStream = await contentProvider.OpenPageAsync(comicId, 1, CancellationToken.None);
        Assert.True(pageStream.Length > 0);
    }
}
