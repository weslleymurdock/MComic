using MComic.Application.Abstractions.Persistence;
using MComic.Application.Abstractions.Providers;
using MComic.Application.Abstractions.Storage;
using MComic.Application.Contracts;
using MComic.Application.Exceptions;
using MComic.Application.Services;
using MComic.Domain.Entities;
using MComic.Domain.Enums;
using MComic.Domain.ValueObjects;
using NSubstitute;
using Xunit;

namespace MComic.Application.Tests.Services;

/// <summary>
/// Verifies download orchestration and local offline library queries in <see cref="ComicDownloadService"/> and <see cref="LocalLibraryService"/>.
/// </summary>
public sealed class DownloadAndLocalLibraryServiceTests
{
    /// <summary>
    /// Fixed reference timestamp for deterministic tests.
    /// </summary>
    private static readonly DateTimeOffset BaseTime = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// Verifies that downloading an already-stored comic reuses existing content when overwrite is false.
    /// </summary>
    [Fact]
    public async Task DownloadComicAsync_ReusesExistingContentWhenNotOverwriting()
    {
        var repo = Substitute.For<IComicLibraryRepository>();
        var storage = Substitute.For<ILocalComicStorage>();
        var storageProvider = Substitute.For<IComicStorageProvider>();
        storageProvider.ProviderId.Returns("test-provider");

        var comic = CreateComic("comic-1", sizeBytes: 100);
        var existingContent = new LocalComicContent(comic.Id, "Comics/comic-1.cbz", comic.FileInfo, BaseTime);

        repo.GetComicByIdAsync(comic.Id, Arg.Any<CancellationToken>()).Returns(comic);
        storage.GetLocalContentAsync(comic.Id, Arg.Any<CancellationToken>()).Returns(existingContent);

        var service = new ComicDownloadService(
            repo,
            new ComicProviderRegistry([], [storageProvider]),
            storage);

        var result = await service.DownloadComicAsync(
            new DownloadComicRequest("comic-1", OverwriteExisting: false),
            progress: null,
            TestContext.Current.CancellationToken);

        Assert.True(result.AlreadyDownloaded);
        Assert.Equal(existingContent, result.Content);
        await storageProvider.DidNotReceive().OpenReadAsync(Arg.Any<ProviderContentReference>(), Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// Verifies that downloading streams content from the storage provider into local storage and reports progress.
    /// </summary>
    [Fact]
    public async Task DownloadComicAsync_StreamsContentAndReportsProgress()
    {
        var repo = Substitute.For<IComicLibraryRepository>();
        var storage = Substitute.For<ILocalComicStorage>();
        var storageProvider = Substitute.For<IComicStorageProvider>();
        storageProvider.ProviderId.Returns("test-provider");

        var payload = new byte[64];
        Array.Fill(payload, (byte)42);

        var comic = CreateComic("comic-1", sizeBytes: payload.Length);
        var savedContent = new LocalComicContent(comic.Id, "Comics/comic-1.cbz", comic.FileInfo, BaseTime);

        repo.GetComicByIdAsync(comic.Id, Arg.Any<CancellationToken>()).Returns(comic);
        storage.GetLocalContentAsync(comic.Id, Arg.Any<CancellationToken>()).Returns((LocalComicContent?)null);
        storageProvider.OpenReadAsync(comic.ContentReference, Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult<Stream>(new MemoryStream(payload)));

        byte[]? capturedBytes = null;
        storage.SaveContentAsync(comic.Id, comic.FileInfo, Arg.Any<Stream>(), Arg.Any<CancellationToken>())
            .Returns(async callInfo =>
            {
                var input = callInfo.ArgAt<Stream>(2);
                using var copy = new MemoryStream();
                await input.CopyToAsync(copy, callInfo.ArgAt<CancellationToken>(3));
                capturedBytes = copy.ToArray();
                return savedContent;
            });

        var reported = new List<DownloadProgress>();
        var progress = new SynchronousProgress(reported.Add);

        var service = new ComicDownloadService(
            repo,
            new ComicProviderRegistry([], [storageProvider]),
            storage);

        var result = await service.DownloadComicAsync(
            new DownloadComicRequest("comic-1"),
            progress,
            TestContext.Current.CancellationToken);

        Assert.False(result.AlreadyDownloaded);
        Assert.Equal(savedContent, result.Content);
        Assert.Equal(payload, capturedBytes);
        Assert.NotEmpty(reported);
        Assert.Equal(100.0, reported[^1].Percentage);
    }

    /// <summary>
    /// Verifies that <see cref="LocalLibraryService"/> returns local content descriptors and throws when content is missing.
    /// </summary>
    [Fact]
    public async Task LocalLibraryService_QueriesLocalContentAndValidatesInputs()
    {
        var storage = Substitute.For<ILocalComicStorage>();
        var comicId = ComicId.Create("comic-1");
        var localContent = new LocalComicContent(
            comicId,
            "Comics/comic-1.cbz",
            new ComicFileInfo("comic-1.cbz", ComicFormat.Cbz),
            BaseTime);

        storage.GetAllLocalContentAsync(Arg.Any<CancellationToken>()).Returns([localContent]);
        storage.GetLocalContentAsync(comicId, Arg.Any<CancellationToken>()).Returns(localContent);
        storage.ExistsAsync(comicId, Arg.Any<CancellationToken>()).Returns(true);

        var service = new LocalLibraryService(storage);

        Assert.Single(await service.GetLocallyAvailableComicsAsync(TestContext.Current.CancellationToken));
        Assert.Equal(localContent, await service.GetLocalComicContentAsync("comic-1", TestContext.Current.CancellationToken));
        Assert.True(await service.IsAvailableOfflineAsync("comic-1", TestContext.Current.CancellationToken));

        await Assert.ThrowsAsync<NotFoundException>(() =>
            service.GetLocalComicContentAsync("missing", TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<ValidationException>(() =>
            service.IsAvailableOfflineAsync("", TestContext.Current.CancellationToken));
    }

    /// <summary>
    /// Creates a sample <see cref="ComicBook"/> for download tests.
    /// </summary>
    /// <param name="id">The comic identifier.</param>
    /// <param name="sizeBytes">The expected file size in bytes.</param>
    /// <returns>A configured <see cref="ComicBook"/>.</returns>
    private static ComicBook CreateComic(string id, long sizeBytes)
    {
        return new ComicBook(
            ComicId.Create(id),
            "Downloadable Comic",
            new ProviderContentReference("test-provider", "file-123"),
            new ComicFileInfo("downloadable.cbz", ComicFormat.Cbz, sizeBytes),
            BaseTime);
    }

    /// <summary>
    /// Synchronous <see cref="IProgress{T}"/> test double avoiding thread-pool timing flakiness.
    /// </summary>
    /// <param name="onReport">The callback invoked synchronously on each progress report.</param>
    private sealed class SynchronousProgress(Action<DownloadProgress> onReport) : IProgress<DownloadProgress>
    {
        /// <inheritdoc />
        public void Report(DownloadProgress value) => onReport(value);
    }
}
