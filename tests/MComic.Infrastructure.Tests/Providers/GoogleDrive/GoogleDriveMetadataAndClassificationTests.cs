using System.Net;
using MComic.Application.Abstractions.Providers;
using MComic.Application.Exceptions;
using MComic.Domain.Enums;
using MComic.Domain.ValueObjects;
using MComic.Infrastructure.Providers.GoogleDrive;
using MComic.Infrastructure.Providers.GoogleDrive.Classification;
using MComic.Infrastructure.Providers.GoogleDrive.Mapping;
using MComic.Infrastructure.Providers.GoogleDrive.Models;
using MComic.Infrastructure.Tests.TestHelpers;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace MComic.Infrastructure.Tests.Providers.GoogleDrive;

/// <summary>
/// Unit tests for Google Drive metadata mapping, comic format classification, unsupported file filtering, and cover identification.
/// </summary>
public sealed class GoogleDriveMetadataAndClassificationTests
{
    /// <summary>
    /// Stores the content classifier under test.
    /// </summary>
    private readonly GoogleDriveContentClassifier _classifier = new();

    /// <summary>
    /// Stores the model mapper under test.
    /// </summary>
    private readonly GoogleDriveModelMapper _mapper = new();

    /// <summary>
    /// Verifies that all supported comic archive and document extensions resolve to the expected <see cref="ComicFormat"/>.
    /// </summary>
    /// <param name="fileName">The file name.</param>
    /// <param name="mimeType">The optional MIME type.</param>
    /// <param name="expectedFormat">The expected <see cref="ComicFormat"/>.</param>
    [Theory]
    [InlineData("Batman 01.cbz", "application/octet-stream", ComicFormat.Cbz)]
    [InlineData("Spider-Man.CBR", null, ComicFormat.Cbr)]
    [InlineData("Watchmen.cb7", null, ComicFormat.Cb7)]
    [InlineData("Saga.cbt", null, ComicFormat.Cbt)]
    [InlineData("Graphic Novel.pdf", "application/pdf", ComicFormat.Pdf)]
    [InlineData("NoExtensionPdf", "application/pdf", ComicFormat.Pdf)]
    [InlineData("NoExtensionCbz", "application/vnd.comicbook+zip", ComicFormat.Cbz)]
    public void ResolveComicFileFormat_SupportedFormats_ReturnsExpectedFormat(
        string fileName,
        string? mimeType,
        ComicFormat expectedFormat)
    {
        var dto = new GoogleDriveFileDto
        {
            Id = "file_01",
            Name = fileName,
            MimeType = mimeType,
        };

        Assert.Equal(expectedFormat, _classifier.ResolveComicFileFormat(dto));
    }

    /// <summary>
    /// Verifies that unsupported file types, generic archives, folders, shortcuts, and Google Workspace documents return <see cref="ComicFormat.Unknown"/>.
    /// </summary>
    /// <param name="fileName">The file name.</param>
    /// <param name="mimeType">The MIME type.</param>
    [Theory]
    [InlineData("readme.txt", "text/plain")]
    [InlineData("notes.docx", "application/vnd.openxmlformats-officedocument.wordprocessingml.document")]
    [InlineData("archive.zip", "application/zip")]
    [InlineData("My Google Doc", "application/vnd.google-apps.document")]
    [InlineData("Comics Folder", "application/vnd.google-apps.folder")]
    [InlineData("Shortcut", "application/vnd.google-apps.shortcut")]
    public void ResolveComicFileFormat_UnsupportedFiles_ReturnsUnknown(string fileName, string mimeType)
    {
        var dto = new GoogleDriveFileDto
        {
            Id = "file_unsupported",
            Name = fileName,
            MimeType = mimeType,
        };

        Assert.Equal(ComicFormat.Unknown, _classifier.ResolveComicFileFormat(dto));
    }

    /// <summary>
    /// Verifies that full Google Drive metadata is extracted accurately into <see cref="GoogleDriveFileMetadata"/> and mapped to <see cref="Domain.Entities.ComicBook"/>.
    /// </summary>
    [Fact]
    public void ExtractFileMetadata_CompleteDto_MapsAllAvailableFields()
    {
        var modified = new DateTimeOffset(2026, 3, 15, 10, 30, 0, TimeSpan.Zero);
        var dto = new GoogleDriveFileDto
        {
            Id = "file_meta_1",
            Name = "Sandman 01.cbz",
            MimeType = "application/vnd.comicbook+zip",
            Size = 52_428_800,
            ModifiedTime = modified,
            Parents = ["parent_folder_99"],
            WebViewLink = "https://drive.google.com/file/d/file_meta_1/view",
            Md5Checksum = "0123456789abcdef0123456789abcdef",
            Description = "First issue in the series.",
            Capabilities = new GoogleDriveCapabilitiesDto { CanDownload = true },
        };

        var extracted = _mapper.ExtractFileMetadata(dto);
        var comic = _mapper.MapFileToComicBook(dto, ComicFormat.Cbz, coverImage: null, DateTimeOffset.UtcNow);

        Assert.Equal("file_meta_1", extracted.Id);
        Assert.Equal("Sandman 01.cbz", extracted.Name);
        Assert.Equal("application/vnd.comicbook+zip", extracted.MimeType);
        Assert.Equal(52_428_800, extracted.SizeBytes);
        Assert.Equal(modified, extracted.ModifiedTime);
        Assert.Equal("parent_folder_99", extracted.ParentFolderId);
        Assert.Equal(new Uri("https://drive.google.com/file/d/file_meta_1/view"), extracted.WebViewUri);
        Assert.True(extracted.CanDownload);

        Assert.Equal("Sandman 01", comic.Title);
        Assert.Equal(52_428_800, comic.FileInfo.FileSizeBytes);
        Assert.Equal("0123456789abcdef0123456789abcdef", comic.FileInfo.Checksum);
        Assert.Equal(modified, comic.CreatedAt);
        Assert.Equal("First issue in the series.", comic.Metadata.Summary);
    }

    /// <summary>
    /// Verifies that missing optional metadata fields and unsafe path traversal characters in remote names are handled safely.
    /// </summary>
    [Fact]
    public void MapFileToComicBook_MissingOptionalMetadataAndUnsafeName_NormalizesSafely()
    {
        var fallbackNow = new DateTimeOffset(2026, 4, 1, 8, 0, 0, TimeSpan.Zero);
        var dto = new GoogleDriveFileDto
        {
            Id = "file_minimal",
            Name = "../evil/path\\Issue 01.cbz",
        };

        var comic = _mapper.MapFileToComicBook(dto, ComicFormat.Cbz, coverImage: null, fallbackNow);

        Assert.DoesNotContain("..", comic.FileInfo.FileName, StringComparison.Ordinal);
        Assert.DoesNotContain('/', comic.FileInfo.FileName);
        Assert.DoesNotContain('\\', comic.FileInfo.FileName);
        Assert.Null(comic.FileInfo.FileSizeBytes);
        Assert.Null(comic.FileInfo.ContentType);
        Assert.Equal(fallbackNow, comic.CreatedAt);
        Assert.Equal(ComicMetadata.Empty, comic.Metadata);
    }

    /// <summary>
    /// Verifies cover identification priority: matching comic stem, explicit comic cover suffix, and single-comic folder cover.
    /// </summary>
    [Fact]
    public void FindMatchingCoverForComic_MatchesStemSuffixAndSingleFolderCover()
    {
        var comic = new GoogleDriveFileDto { Id = "c1", Name = "Issue 01.cbz" };
        var stemCover = new GoogleDriveFileDto { Id = "img1", Name = "Issue 01.png", MimeType = "image/png" };
        var suffixCover = new GoogleDriveFileDto { Id = "img2", Name = "Issue 01.cover.jpg", MimeType = "image/jpeg" };
        var folderCover = new GoogleDriveFileDto { Id = "img3", Name = "cover.jpg", MimeType = "image/jpeg" };

        Assert.Equal("img1", _classifier.FindMatchingCoverForComic(comic, [folderCover, suffixCover, stemCover], isSingleComicInFolder: true)?.Id);
        Assert.Equal("img2", _classifier.FindMatchingCoverForComic(comic, [folderCover, suffixCover], isSingleComicInFolder: true)?.Id);
        Assert.Equal("img3", _classifier.FindMatchingCoverForComic(comic, [folderCover], isSingleComicInFolder: true)?.Id);
        Assert.Null(_classifier.FindMatchingCoverForComic(comic, [folderCover], isSingleComicInFolder: false));
    }

    /// <summary>
    /// Verifies that <see cref="IComicProvider.GetMetadataAsync"/> returns metadata for supported files and throws for unsupported files.
    /// </summary>
    [Fact]
    public async Task GetMetadataAsync_SupportedAndUnsupportedFiles_BehavesAsExpected()
    {
        var handler = new StubHttpMessageHandler((request, _, _) =>
        {
            if (request.RequestUri!.PathAndQuery.Contains("valid_comic", StringComparison.Ordinal))
            {
                return Task.FromResult(StubHttpMessageHandler.JsonResponse(HttpStatusCode.OK, """
                {
                  "id": "valid_comic",
                  "name": "Saga 01.cbz",
                  "mimeType": "application/vnd.comicbook+zip",
                  "description": "Space opera comic."
                }
                """));
            }

            return Task.FromResult(StubHttpMessageHandler.JsonResponse(HttpStatusCode.OK, """
            {
              "id": "notes_file",
              "name": "notes.txt",
              "mimeType": "text/plain"
            }
            """));
        });

        using var serviceProvider = GoogleDriveTestHarness.BuildServiceProvider(handler);
        var driveProvider = serviceProvider.GetRequiredService<IComicProviderRegistry>()
            .GetProvider(GoogleDriveProviderConstants.ProviderId);

        var metadata = await driveProvider.GetMetadataAsync(
            new ProviderContentReference(GoogleDriveProviderConstants.ProviderId, "valid_comic"),
            TestContext.Current.CancellationToken);

        Assert.Equal("Space opera comic.", metadata.Summary);

        await Assert.ThrowsAsync<UnsupportedComicFormatException>(() =>
            driveProvider.GetMetadataAsync(
                new ProviderContentReference(GoogleDriveProviderConstants.ProviderId, "notes_file"),
                TestContext.Current.CancellationToken));
    }
}
