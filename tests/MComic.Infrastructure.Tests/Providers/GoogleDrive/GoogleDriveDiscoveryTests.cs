using System.Net;
using MComic.Application.Abstractions.Providers;
using MComic.Application.Contracts;
using MComic.Application.Exceptions;
using MComic.Application.Services;
using MComic.Domain.Enums;
using MComic.Domain.ValueObjects;
using MComic.Infrastructure.Providers.GoogleDrive;
using MComic.Infrastructure.Tests.TestHelpers;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace MComic.Infrastructure.Tests.Providers.GoogleDrive;

/// <summary>
/// Integration-style tests for Google Drive public folder and comic discovery using mocked Google Drive API v3 HTTP responses.
/// </summary>
public sealed class GoogleDriveDiscoveryTests
{
    /// <summary>
    /// Verifies that a public folder URL resolves to collections in deterministic natural order.
    /// </summary>
    [Fact]
    public async Task DiscoverCollectionsAsync_PublicFolderUrl_ResolvesSubfoldersDeterministically()
    {
        var handler = new StubHttpMessageHandler((request, _, _) =>
        {
            var pathAndQuery = request.RequestUri!.PathAndQuery;

            if (pathAndQuery.Contains("/files/folder_root?", StringComparison.Ordinal))
            {
                return Task.FromResult(StubHttpMessageHandler.JsonResponse(HttpStatusCode.OK, """
                {
                  "id": "folder_root",
                  "name": "Comics Library",
                  "mimeType": "application/vnd.google-apps.folder",
                  "webViewLink": "https://drive.google.com/drive/folders/folder_root"
                }
                """));
            }

            if (pathAndQuery.Contains("/files?q=", StringComparison.Ordinal))
            {
                return Task.FromResult(StubHttpMessageHandler.JsonResponse(HttpStatusCode.OK, """
                {
                  "files": [
                    { "id": "sub_10", "name": "Volume 10", "mimeType": "application/vnd.google-apps.folder" },
                    { "id": "sub_2", "name": "Volume 2", "mimeType": "application/vnd.google-apps.folder" },
                    { "id": "sub_1", "name": "Volume 1", "mimeType": "application/vnd.google-apps.folder" }
                  ]
                }
                """));
            }

            return Task.FromResult(StubHttpMessageHandler.DriveErrorResponse(HttpStatusCode.NotFound, "notFound", "Not found"));
        });

        using var provider = GoogleDriveTestHarness.BuildServiceProvider(handler);
        var discoveryService = provider.GetRequiredService<IComicDiscoveryService>();

        var response = await discoveryService.DiscoverCollectionsAsync(
            new GetCollectionsRequest(
                GoogleDriveProviderConstants.ProviderId,
                "https://drive.google.com/drive/folders/folder_root?usp=sharing&resourcekey=0-rootkey"),
            TestContext.Current.CancellationToken);

        Assert.Equal(3, response.Collections.Count);
        Assert.Equal(["Volume 1", "Volume 2", "Volume 10"], response.Collections.Select(c => c.Name).ToArray());
        Assert.All(handler.Requests, r => Assert.Equal("folder_root/0-rootkey", r.ResourceKeysHeader));
    }

    /// <summary>
    /// Verifies that an empty public folder returns the root collection and zero comics.
    /// </summary>
    [Fact]
    public async Task DiscoverComicsAsync_EmptyFolder_ReturnsEmptyList()
    {
        var handler = new StubHttpMessageHandler((request, _, _) =>
        {
            var pathAndQuery = request.RequestUri!.PathAndQuery;
            if (pathAndQuery.Contains("/files/empty_folder?", StringComparison.Ordinal))
            {
                return Task.FromResult(StubHttpMessageHandler.JsonResponse(HttpStatusCode.OK, """
                {
                  "id": "empty_folder",
                  "name": "Empty Shelf",
                  "mimeType": "application/vnd.google-apps.folder"
                }
                """));
            }

            return Task.FromResult(StubHttpMessageHandler.JsonResponse(HttpStatusCode.OK, """{ "files": [] }"""));
        });

        using var serviceProvider = GoogleDriveTestHarness.BuildServiceProvider(handler);
        var driveProvider = serviceProvider.GetRequiredService<IComicProviderRegistry>()
            .GetProvider(GoogleDriveProviderConstants.ProviderId);

        var rootRef = new ProviderContentReference(GoogleDriveProviderConstants.ProviderId, "empty_folder");
        var collections = await driveProvider.DiscoverCollectionsAsync(rootRef, TestContext.Current.CancellationToken);
        var comics = await driveProvider.DiscoverComicsAsync(rootRef, TestContext.Current.CancellationToken);

        Assert.Single(collections);
        Assert.Equal("Empty Shelf", collections[0].Name);
        Assert.Empty(comics);
    }

    /// <summary>
    /// Verifies that folder discovery follows <c>nextPageToken</c> across multiple pages and deduplicates repeated entries.
    /// </summary>
    [Fact]
    public async Task DiscoverComicsAsync_PaginatedFolderWithDuplicates_DeduplicatesAndOrdersComics()
    {
        var handler = new StubHttpMessageHandler((request, _, _) =>
        {
            var pathAndQuery = request.RequestUri!.PathAndQuery;

            if (pathAndQuery.Contains("/files/paged_folder?", StringComparison.Ordinal))
            {
                return Task.FromResult(StubHttpMessageHandler.JsonResponse(HttpStatusCode.OK, """
                {
                  "id": "paged_folder",
                  "name": "Paged Series",
                  "mimeType": "application/vnd.google-apps.folder"
                }
                """));
            }

            if (pathAndQuery.Contains("pageToken=token_2", StringComparison.Ordinal))
            {
                return Task.FromResult(StubHttpMessageHandler.JsonResponse(HttpStatusCode.OK, """
                {
                  "files": [
                    { "id": "comic_2", "name": "Issue 2.cbz", "mimeType": "application/vnd.comicbook+zip", "size": "2048" },
                    { "id": "comic_3", "name": "Issue 3.pdf", "mimeType": "application/pdf", "size": "3072" }
                  ]
                }
                """));
            }

            return Task.FromResult(StubHttpMessageHandler.JsonResponse(HttpStatusCode.OK, """
            {
              "nextPageToken": "token_2",
              "files": [
                { "id": "comic_10", "name": "Issue 10.cbz", "mimeType": "application/vnd.comicbook+zip", "size": "10240" },
                { "id": "comic_2", "name": "Issue 2.cbz", "mimeType": "application/vnd.comicbook+zip", "size": "2048" }
              ]
            }
            """));
        });

        using var serviceProvider = GoogleDriveTestHarness.BuildServiceProvider(handler);
        var driveProvider = serviceProvider.GetRequiredService<IComicProviderRegistry>()
            .GetProvider(GoogleDriveProviderConstants.ProviderId);

        var comics = await driveProvider.DiscoverComicsAsync(
            new ProviderContentReference(GoogleDriveProviderConstants.ProviderId, "paged_folder"),
            TestContext.Current.CancellationToken);

        Assert.Equal(3, comics.Count);
        Assert.Equal(["Issue 2", "Issue 3", "Issue 10"], comics.Select(c => c.Title).ToArray());
        Assert.Equal(ComicFormat.Pdf, comics[1].Format);
    }

    /// <summary>
    /// Verifies that nested folders are recursively discovered, including both archive comics and image-folder comics.
    /// </summary>
    [Fact]
    public async Task DiscoverComicsAsync_NestedFolders_DiscoversArchivesAndImageFolderComics()
    {
        var handler = new StubHttpMessageHandler((request, _, _) =>
        {
            var pathAndQuery = request.RequestUri!.PathAndQuery;

            if (pathAndQuery.Contains("/files/root_nested?", StringComparison.Ordinal))
            {
                return Task.FromResult(StubHttpMessageHandler.JsonResponse(HttpStatusCode.OK, """
                {
                  "id": "root_nested",
                  "name": "Library Root",
                  "mimeType": "application/vnd.google-apps.folder"
                }
                """));
            }

            if (pathAndQuery.Contains("root_nested", StringComparison.Ordinal))
            {
                return Task.FromResult(StubHttpMessageHandler.JsonResponse(HttpStatusCode.OK, """
                {
                  "files": [
                    { "id": "archive_sub", "name": "Archives", "mimeType": "application/vnd.google-apps.folder" },
                    { "id": "images_sub", "name": "Chapter 01", "mimeType": "application/vnd.google-apps.folder" }
                  ]
                }
                """));
            }

            if (pathAndQuery.Contains("archive_sub", StringComparison.Ordinal))
            {
                return Task.FromResult(StubHttpMessageHandler.JsonResponse(HttpStatusCode.OK, """
                {
                  "files": [
                    { "id": "cbz_01", "name": "Hero 01.cbz", "mimeType": "application/vnd.comicbook+zip", "size": "4096" },
                    { "id": "cov_01", "name": "Hero 01.jpg", "mimeType": "image/jpeg", "size": "512" }
                  ]
                }
                """));
            }

            if (pathAndQuery.Contains("images_sub", StringComparison.Ordinal))
            {
                return Task.FromResult(StubHttpMessageHandler.JsonResponse(HttpStatusCode.OK, """
                {
                  "files": [
                    { "id": "img_10", "name": "page10.png", "mimeType": "image/png", "size": "1000", "imageMediaMetadata": { "width": 800, "height": 1200 } },
                    { "id": "img_2", "name": "page2.png", "mimeType": "image/png", "size": "900", "imageMediaMetadata": { "width": 800, "height": 1200 } },
                    { "id": "img_cov", "name": "cover.jpg", "mimeType": "image/jpeg", "size": "500" }
                  ]
                }
                """));
            }

            return Task.FromResult(StubHttpMessageHandler.JsonResponse(HttpStatusCode.OK, """{ "files": [] }"""));
        });

        using var serviceProvider = GoogleDriveTestHarness.BuildServiceProvider(handler);
        var driveProvider = serviceProvider.GetRequiredService<IComicProviderRegistry>()
            .GetProvider(GoogleDriveProviderConstants.ProviderId);

        var comics = await driveProvider.DiscoverComicsAsync(
            new ProviderContentReference(GoogleDriveProviderConstants.ProviderId, "root_nested"),
            TestContext.Current.CancellationToken);

        Assert.Equal(2, comics.Count);

        var archiveComic = Assert.Single(comics, c => c.Format == ComicFormat.Cbz);
        Assert.Equal("Hero 01", archiveComic.Title);
        Assert.Equal("cov_01", archiveComic.CoverReference?.ResourceId);

        var imageComic = Assert.Single(comics, c => c.Format == ComicFormat.ImageFolder);
        Assert.Equal("Chapter 01", imageComic.Title);
        Assert.Equal("img_cov", imageComic.CoverReference?.ResourceId);
        Assert.Equal(2, imageComic.PageCount);
        Assert.Equal(["page2.png", "page10.png"], imageComic.Pages.Select(p => p.ResourceKey).ToArray());
        Assert.Equal(800, imageComic.Pages[0].Width);
        Assert.Equal(1200, imageComic.Pages[0].Height);
    }

    /// <summary>
    /// Verifies that a direct public file URL resolves to a single comic book.
    /// </summary>
    [Fact]
    public async Task DiscoverComicsAsync_DirectPublicFileUrl_ReturnsSingleComicBook()
    {
        var handler = new StubHttpMessageHandler((_, _, _) =>
            Task.FromResult(StubHttpMessageHandler.JsonResponse(HttpStatusCode.OK, """
            {
              "id": "direct_cbz_01",
              "name": "One Shot.cbz",
              "mimeType": "application/vnd.comicbook+zip",
              "size": "8192",
              "webViewLink": "https://drive.google.com/file/d/direct_cbz_01/view"
            }
            """)));

        using var serviceProvider = GoogleDriveTestHarness.BuildServiceProvider(handler);
        var discoveryService = serviceProvider.GetRequiredService<IComicDiscoveryService>();

        var response = await discoveryService.DiscoverComicsAsync(
            new DiscoverComicsRequest(
                GoogleDriveProviderConstants.ProviderId,
                "https://drive.google.com/file/d/direct_cbz_01/view?usp=sharing"),
            TestContext.Current.CancellationToken);

        var comic = Assert.Single(response.Comics);
        Assert.Equal("One Shot", comic.Title);
        Assert.Equal(ComicFormat.Cbz, comic.Format);
    }

    /// <summary>
    /// Verifies that inaccessible (403) and missing (404) folders map to <see cref="ProviderAccessException"/> and <see cref="NotFoundException"/>.
    /// </summary>
    [Fact]
    public async Task DiscoverComicsAsync_InaccessibleAndMissingFolders_ThrowExpectedExceptions()
    {
        var handler = new StubHttpMessageHandler((request, _, _) =>
        {
            if (request.RequestUri!.PathAndQuery.Contains("private_folder", StringComparison.Ordinal))
            {
                return Task.FromResult(StubHttpMessageHandler.DriveErrorResponse(
                    HttpStatusCode.Forbidden,
                    "insufficientFilePermissions",
                    "The user does not have sufficient permissions for this file."));
            }

            return Task.FromResult(StubHttpMessageHandler.DriveErrorResponse(
                HttpStatusCode.NotFound,
                "notFound",
                "File not found."));
        });

        using var serviceProvider = GoogleDriveTestHarness.BuildServiceProvider(handler);
        var driveProvider = serviceProvider.GetRequiredService<IComicProviderRegistry>()
            .GetProvider(GoogleDriveProviderConstants.ProviderId);

        await Assert.ThrowsAsync<ProviderAccessException>(() =>
            driveProvider.DiscoverComicsAsync(
                new ProviderContentReference(GoogleDriveProviderConstants.ProviderId, "private_folder"),
                TestContext.Current.CancellationToken));

        await Assert.ThrowsAsync<NotFoundException>(() =>
            driveProvider.DiscoverComicsAsync(
                new ProviderContentReference(GoogleDriveProviderConstants.ProviderId, "missing_folder"),
                TestContext.Current.CancellationToken));
    }

    /// <summary>
    /// Verifies that Google Drive shortcuts are explicitly rejected with <see cref="ProviderAccessException"/> when targeted directly.
    /// </summary>
    [Fact]
    public async Task DiscoverComicsAsync_GoogleDriveShortcut_ThrowsProviderAccessException()
    {
        var handler = new StubHttpMessageHandler((_, _, _) =>
            Task.FromResult(StubHttpMessageHandler.JsonResponse(HttpStatusCode.OK, """
            {
              "id": "shortcut_01",
              "name": "Shortcut to Comics",
              "mimeType": "application/vnd.google-apps.shortcut",
              "shortcutDetails": {
                "targetId": "target_folder",
                "targetMimeType": "application/vnd.google-apps.folder"
              }
            }
            """)));

        using var serviceProvider = GoogleDriveTestHarness.BuildServiceProvider(handler);
        var driveProvider = serviceProvider.GetRequiredService<IComicProviderRegistry>()
            .GetProvider(GoogleDriveProviderConstants.ProviderId);

        await Assert.ThrowsAsync<ProviderAccessException>(() =>
            driveProvider.DiscoverComicsAsync(
                new ProviderContentReference(GoogleDriveProviderConstants.ProviderId, "shortcut_01"),
                TestContext.Current.CancellationToken));
    }
}
