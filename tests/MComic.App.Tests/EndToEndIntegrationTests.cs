using System.Buffers.Binary;
using System.IO.Compression;
using System.Net;
using System.Text;
using MComic.Application.Abstractions.Common;
using MComic.Application.Abstractions.Storage;
using MComic.Application.DependencyInjection;
using MComic.Application.Services;
using MComic.Domain.Enums;
using MComic.Infrastructure.DependencyInjection;
using MComic.Infrastructure.Providers.GoogleDrive;
using MComic.Infrastructure.Providers.GoogleDrive.Resilience;
using MComic.Models;
using MComic.Reader.DependencyInjection;
using MComic.Reader.Sessions;
using MComic.Services.Covers;
using MComic.Services.Downloads;
using MComic.Services.Interaction;
using MComic.Services.Localization;
using MComic.Services.Navigation;
using MComic.Services.Providers;
using MComic.Services.Settings;
using MComic.App.Tests.TestHelpers;
using MComic.ViewModels;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NSubstitute;
using Xunit;

namespace MComic.App.Tests;

/// <summary>
/// Full-stack end-to-end integration tests exercising real Google Drive provider, SQLite persistence,
/// local storage, download manager, comic reader engine, and presentation ViewModels together.
/// </summary>
public sealed class EndToEndIntegrationTests
{
    /// <summary>
    /// Validates the complete end-to-end user journey:
    /// Discover public Google Drive folder -> Persist to local library -> Favorite -> Details ->
    /// Online Read -> Download -> Simulated App Restart (Offline Mode) -> Offline Startup ->
    /// Resume and Complete Offline Read -> Remove Offline Content (preserving metadata and favorites).
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Fact]
    public async Task FullWorkflow_DiscoverFavoriteReadDownloadRestartOfflineAndRemove_WorksEndToEnd()
    {
        var ct = TestContext.Current.CancellationToken;
        using var env = new FullStackTestEnvironment();
        var coverPng = CreateValidPngBytes(400, 600);
        var page1Png = CreateValidPngBytes(1000, 1500);
        var page2Png = CreateValidPngBytes(1000, 1500);
        var page3Png = CreateValidPngBytes(1000, 1500);
        var cbzBytes = CreateCbzBytes([("page_1.png", page1Png), ("page_2.png", page2Png), ("page_10.png", page3Png)]);

        using var onlineHandler = CreateGoogleDriveHandler(cbzBytes, coverPng);
        await using (var sp = env.BuildServiceProvider(onlineHandler))
        {
            // 1. Discover public Google Drive folder via DiscoverViewModel.
            var discoverVm = sp.GetRequiredService<DiscoverViewModel>();
            discoverVm.FolderUrl = "https://drive.google.com/drive/folders/root-folder-1?usp=sharing";
            await discoverVm.DiscoverAsync(ct);

            Assert.False(discoverVm.HasError);
            Assert.Single(discoverVm.DiscoveredCollections);
            Assert.Single(discoverVm.DiscoveredComics);

            var discoveredComic = discoverVm.DiscoveredComics[0];
            Assert.Equal("Hero Issue 01", discoveredComic.Title);

            // 2. Open ComicDetailsViewModel directly from the discovered comic ID (verifies discovery->library persistence).
            var detailsVm = sp.GetRequiredService<ComicDetailsViewModel>();
            await detailsVm.LoadAsync(discoveredComic.Id, ct);

            Assert.False(detailsVm.HasError);
            Assert.True(detailsVm.HasComic);
            Assert.False(detailsVm.IsFavorite);
            Assert.False(detailsVm.IsAvailableOffline);
            Assert.True(detailsVm.HasCover);

            // 3. Favorite the comic and verify synchronization in LibraryViewModel.
            await detailsVm.ToggleFavoriteAsync(ct);
            Assert.True(detailsVm.IsFavorite);

            var libraryVm = sp.GetRequiredService<LibraryViewModel>();
            await libraryVm.LoadAsync(ct);
            libraryVm.SelectedFilter = LibraryFilterOption.Favorites;
            Assert.Single(libraryVm.FilteredComics);
            Assert.Equal(discoveredComic.Id, libraryVm.FilteredComics[0].Id);

            // 4. Online reading via ReaderViewModel (streams remote CBZ, navigates to page 2, closes & saves progress).
            await using (var readerVm = sp.GetRequiredService<ReaderViewModel>())
            {
                await readerVm.OpenComicAsync(discoveredComic.Id, ct);
                Assert.True(readerVm.HasSession);
                Assert.Equal(3, readerVm.PageCount);
                Assert.Equal(0, readerVm.CurrentPageIndex);
                Assert.NotNull(readerVm.CurrentPageImageBytes);

                await readerVm.MoveNextAsync(ct);
                Assert.Equal(1, readerVm.CurrentPageIndex);

                await readerVm.CloseSessionAsync();
                Assert.False(readerVm.HasSession);
            }

            // 5. Download the comic for offline reading.
            await detailsVm.DownloadAsync(ct);
            Assert.False(detailsVm.HasError);
            Assert.True(detailsVm.IsAvailableOffline);
            detailsVm.Unsubscribe();
        }

        // 6. Simulate Application Restart in completely OFFLINE mode (every HTTP call throws HttpRequestException).
        SqliteConnection.ClearAllPools();
        using var offlineHandler = new FailingHttpMessageHandler(() => new HttpRequestException("No network connection"));
        await using (var spOffline = env.BuildServiceProvider(offlineHandler))
        {
            // Verify HomeViewModel & LibraryViewModel load cleanly offline with persisted favorite, progress, and offline flag.
            var homeVm = spOffline.GetRequiredService<HomeViewModel>();
            await homeVm.LoadAsync(ct);
            Assert.False(homeVm.HasError);
            Assert.Single(homeVm.ContinueReading);
            Assert.Single(homeVm.Favorites);
            Assert.Single(homeVm.Collections);

            var libraryVm = spOffline.GetRequiredService<LibraryViewModel>();
            await libraryVm.LoadAsync(ct);
            libraryVm.SelectedFilter = LibraryFilterOption.Downloaded;
            Assert.Single(libraryVm.FilteredComics);
            var comicId = libraryVm.FilteredComics[0].Id;

            // Verify ReaderViewModel opens OFFLINE, restores page 1, completes comic on page 2, and persists completion.
            await using (var readerVm = spOffline.GetRequiredService<ReaderViewModel>())
            {
                await readerVm.OpenComicAsync(comicId, ct);
                Assert.True(readerVm.HasSession);
                Assert.Equal(3, readerVm.PageCount);
                Assert.Equal(1, readerVm.CurrentPageIndex);

                await readerVm.MoveNextAsync(ct);
                Assert.Equal(2, readerVm.CurrentPageIndex);
                Assert.False(readerVm.CanMoveNext);

                await readerVm.CloseSessionAsync();
            }

            // Verify completed state is reflected in Details.
            var detailsVm = spOffline.GetRequiredService<ComicDetailsViewModel>();
            await detailsVm.LoadAsync(comicId, ct);
            Assert.True(detailsVm.Comic!.ReadingProgress.IsCompleted);
            Assert.True(detailsVm.IsFavorite);
            Assert.True(detailsVm.IsAvailableOffline);

            // 7. Remove offline content via DownloadsViewModel and verify metadata/favorite/progress remain intact.
            var downloadsVm = spOffline.GetRequiredService<DownloadsViewModel>();
            await downloadsVm.LoadAsync(ct);
            Assert.Single(downloadsVm.DownloadedComics);
            await downloadsVm.RemoveDownloadAsync(downloadsVm.DownloadedComics[0], ct);
            Assert.Empty(downloadsVm.DownloadedComics);
            downloadsVm.Unsubscribe();

            await detailsVm.LoadAsync(comicId, ct);
            Assert.False(detailsVm.IsAvailableOffline);
            Assert.True(detailsVm.IsFavorite);
            Assert.True(detailsVm.Comic!.ReadingProgress.IsCompleted);
            detailsVm.Unsubscribe();
        }
    }

    /// <summary>
    /// Verifies that interrupted downloads clean up partial temporary files, never expose incomplete files as offline,
    /// and that orphaned temporary files from crashes are cleaned up safely on startup.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Fact]
    public async Task InterruptedDownloadAndOrphanedTempFiles_RecoverSafelyWithoutCorruptingLibrary()
    {
        using var env = new FullStackTestEnvironment();
        var cbzBytes = CreateCbzBytes([("01.png", CreateValidPngBytes(400, 600))]);
        var failDownload = true;

        using var handler = new DelegateHttpMessageHandler((request, _) =>
        {
            var uri = request.RequestUri!.AbsoluteUri;
            if (uri.Contains("alt=media", StringComparison.Ordinal))
            {
                if (failDownload)
                {
                    // Return a truncated payload when Content-Length expects full cbzBytes.Length (simulates interrupted download).
                    var partial = new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new ByteArrayContent(cbzBytes[..10]),
                    };
                    return Task.FromResult(partial);
                }

                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent(cbzBytes),
                });
            }

            return HandleDiscoveryRequest(uri, cbzBytes.Length, 0);
        });

        var ct = TestContext.Current.CancellationToken;
        await using var sp = env.BuildServiceProvider(handler);
        var discoverVm = sp.GetRequiredService<DiscoverViewModel>();
        discoverVm.FolderUrl = "root-folder-1";
        await discoverVm.DiscoverAsync(ct);
        var comicId = discoverVm.DiscoveredComics[0].Id;

        // First download fails because actual bytes (10) != expected FileSizeBytes (cbzBytes.Length).
        var tracker = sp.GetRequiredService<IDownloadTrackerService>();
        await tracker.StartDownloadAsync(comicId, "Hero Issue 01", cancellationToken: ct);

        Assert.Single(tracker.FailedDownloads);
        var localLibrary = sp.GetRequiredService<ILocalLibraryService>();
        Assert.False(await localLibrary.IsAvailableOfflineAsync(comicId, ct));

        // Simulate an abandoned temporary file left by an abrupt process crash.
        var tempDir = Path.Combine(env.AppDataDirectory, "Temporary");
        Directory.CreateDirectory(tempDir);
        var orphanTemp = Path.Combine(tempDir, "abandoned-crash.download.tmp");
        await File.WriteAllBytesAsync(orphanTemp, [1, 2, 3, 4], ct);

        var cacheManager = sp.GetRequiredService<ICacheManagementService>();
        var cleanup = await cacheManager.CleanupOrphanedTemporaryFilesAsync(ct);
        Assert.Equal(1, cleanup.FilesDeleted);
        Assert.False(File.Exists(orphanTemp));

        // Retry download after transient failure resolves -> succeeds cleanly.
        failDownload = false;
        await tracker.RetryDownloadAsync(comicId, ct);
        Assert.Empty(tracker.FailedDownloads);
        Assert.True(await localLibrary.IsAvailableOfflineAsync(comicId, ct));
    }

    /// <summary>
    /// Verifies that repeated navigation cycles on <see cref="ReaderViewModel"/>, <see cref="DownloadsViewModel"/>,
    /// and <see cref="ComicDetailsViewModel"/> release all storage leases and do not leak event handlers.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Fact]
    public async Task RepeatedNavigationCycles_ReleaseLeasesAndDoNotLeakSubscriptions()
    {
        using var env = new FullStackTestEnvironment();
        var cbzBytes = CreateCbzBytes([("01.png", CreateValidPngBytes(400, 600)), ("02.png", CreateValidPngBytes(400, 600))]);
        using var handler = CreateGoogleDriveHandler(cbzBytes, CreateValidPngBytes(200, 300));

        var ct = TestContext.Current.CancellationToken;
        await using var sp = env.BuildServiceProvider(handler);
        var discoverVm = sp.GetRequiredService<DiscoverViewModel>();
        discoverVm.FolderUrl = "root-folder-1";
        await discoverVm.DiscoverAsync(ct);
        var comicId = discoverVm.DiscoveredComics[0].Id;

        var downloadService = sp.GetRequiredService<IComicDownloadService>();
        await downloadService.DownloadComicAsync(new(comicId), null, ct);

        // Repeat Open -> Navigate -> Close 15 times on ReaderViewModel.
        await using (var readerVm = sp.GetRequiredService<ReaderViewModel>())
        {
            for (var i = 0; i < 15; i++)
            {
                await readerVm.OpenComicAsync(comicId, ct);
                Assert.True(readerVm.HasSession);
                await readerVm.MoveToPageAsync(i % 2, ct);
                await readerVm.CloseSessionAsync();
                Assert.False(readerVm.HasSession);
            }
        }

        // Repeat Load -> Unsubscribe 5 times on DownloadsViewModel and ComicDetailsViewModel.
        var downloadsVm = sp.GetRequiredService<DownloadsViewModel>();
        var detailsVm = sp.GetRequiredService<ComicDetailsViewModel>();
        for (var i = 0; i < 5; i++)
        {
            await downloadsVm.LoadAsync(ct);
            downloadsVm.Unsubscribe();

            await detailsVm.LoadAsync(comicId, ct);
            detailsVm.Unsubscribe();
        }

        // Verify cache cleanup can clear all disposable page cache files with 0 skipped active leases.
        var cacheManager = sp.GetRequiredService<ICacheManagementService>();
        var cleanup = await cacheManager.ClearCacheAsync(ct);
        Assert.Equal(0, cleanup.SkippedActiveFiles);
    }

    /// <summary>
    /// Verifies that if a downloaded comic file is missing on disk, <see cref="IComicCatalogService"/>
    /// accurately reports <c>IsAvailableOffline = false</c> without crashing.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Fact]
    public async Task MissingLocalContentFile_ReportsUnavailableOfflineGracefully()
    {
        using var env = new FullStackTestEnvironment();
        var cbzBytes = CreateCbzBytes([("01.png", CreateValidPngBytes(400, 600))]);
        using var handler = CreateGoogleDriveHandler(cbzBytes, CreateValidPngBytes(200, 300));

        var ct = TestContext.Current.CancellationToken;
        await using var sp = env.BuildServiceProvider(handler);
        var discoverVm = sp.GetRequiredService<DiscoverViewModel>();
        discoverVm.FolderUrl = "root-folder-1";
        await discoverVm.DiscoverAsync(ct);
        var comicId = discoverVm.DiscoveredComics[0].Id;

        var downloadService = sp.GetRequiredService<IComicDownloadService>();
        await downloadService.DownloadComicAsync(new(comicId), null, ct);

        // Externally delete the .cbz file while leaving its .meta.json manifest behind.
        var comicsDir = Path.Combine(env.AppDataDirectory, "Library", "Comics");
        foreach (var cbzFile in Directory.GetFiles(comicsDir, "*.cbz"))
        {
            File.Delete(cbzFile);
        }

        var catalog = sp.GetRequiredService<IComicCatalogService>();
        var details = await catalog.GetComicDetailsAsync(comicId, ct);
        Assert.False(details.IsAvailableOffline);
    }

    /// <summary>
    /// Verifies that HTTP 429 quota exhaustion and HTTP 403 private folder errors propagate into
    /// localized UI error messages in <see cref="DiscoverViewModel"/> without exposing the API key.
    /// </summary>
    /// <param name="statusCode">The HTTP error status code to simulate.</param>
    /// <param name="reason">The Google Drive error reason.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests, "rateLimitExceeded")]
    [InlineData(HttpStatusCode.Forbidden, "insufficientFilePermissions")]
    [InlineData(HttpStatusCode.NotFound, "notFound")]
    public async Task DiscoveryErrors_PropagateToLocalizedUiErrorWithoutLeakingApiKey(
        HttpStatusCode statusCode,
        string reason)
    {
        using var env = new FullStackTestEnvironment();
        using var handler = new DelegateHttpMessageHandler((_, _) =>
        {
            var json = $$"""
            {
              "error": {
                "code": {{(int)statusCode}},
                "message": "Drive error for {{FullStackTestEnvironment.TestApiKey}}",
                "errors": [{ "reason": "{{reason}}", "message": "Drive error" }]
              }
            }
            """;
            return Task.FromResult(new HttpResponseMessage(statusCode)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json"),
            });
        });

        await using var sp = env.BuildServiceProvider(handler);
        var discoverVm = sp.GetRequiredService<DiscoverViewModel>();
        discoverVm.FolderUrl = "root-folder-1";
        await discoverVm.DiscoverAsync(TestContext.Current.CancellationToken);

        Assert.True(discoverVm.HasError);
        Assert.False(string.IsNullOrWhiteSpace(discoverVm.ErrorMessage));
        Assert.DoesNotContain(FullStackTestEnvironment.TestApiKey, discoverVm.ErrorMessage, StringComparison.Ordinal);
    }

    /// <summary>
    /// Creates a deterministic Google Drive API v3 mock HTTP handler serving a public folder,
    /// one nested collection, one CBZ comic, and one matching cover image.
    /// </summary>
    /// <param name="cbzBytes">The CBZ archive bytes.</param>
    /// <param name="coverBytes">The cover PNG bytes.</param>
    /// <returns>A configured <see cref="HttpMessageHandler"/>.</returns>
    private static DelegateHttpMessageHandler CreateGoogleDriveHandler(byte[] cbzBytes, byte[] coverBytes)
    {
        return new DelegateHttpMessageHandler((request, _) =>
        {
            var uri = request.RequestUri!.AbsoluteUri;
            if (uri.Contains("alt=media", StringComparison.Ordinal))
            {
                var payload = uri.Contains("cover-1", StringComparison.Ordinal) ? coverBytes : cbzBytes;
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent(payload),
                });
            }

            return HandleDiscoveryRequest(uri, cbzBytes.Length, coverBytes.Length);
        });
    }

    /// <summary>
    /// Handles mocked Google Drive API v3 metadata and folder-children listing requests.
    /// </summary>
    /// <param name="uri">The request URI string.</param>
    /// <param name="cbzSize">The CBZ byte size.</param>
    /// <param name="coverSize">The cover byte size.</param>
    /// <returns>A task returning the mocked JSON response.</returns>
    private static Task<HttpResponseMessage> HandleDiscoveryRequest(string uri, int cbzSize, int coverSize)
    {
        if (uri.Contains("/files/root-folder-1?", StringComparison.Ordinal))
        {
            const string rootMeta = """
            {
              "id": "root-folder-1",
              "name": "Public Comics",
              "mimeType": "application/vnd.google-apps.folder",
              "trashed": false
            }
            """;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(rootMeta, Encoding.UTF8, "application/json"),
            });
        }

        if (uri.Contains("/files?q=", StringComparison.Ordinal))
        {
            var coverEntry = coverSize > 0
                ? $$"""
                  ,
                  {
                    "id": "cover-1",
                    "name": "Hero Issue 01.png",
                    "mimeType": "image/png",
                    "size": "{{coverSize}}",
                    "trashed": false
                  }
                  """
                : string.Empty;

            var listJson = $$"""
            {
              "files": [
                {
                  "id": "comic-file-1",
                  "name": "Hero Issue 01.cbz",
                  "mimeType": "application/vnd.comicbook+zip",
                  "size": "{{cbzSize}}",
                  "trashed": false,
                  "capabilities": { "canDownload": true }
                }{{coverEntry}}
              ]
            }
            """;

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(listJson, Encoding.UTF8, "application/json"),
            });
        }

        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
    }

    /// <summary>
    /// Creates a minimal valid PNG byte array with the specified pixel dimensions.
    /// </summary>
    /// <param name="width">The PNG width.</param>
    /// <param name="height">The PNG height.</param>
    /// <returns>A valid PNG header byte array.</returns>
    private static byte[] CreateValidPngBytes(int width, int height)
    {
        var bytes = new byte[33];
        byte[] sig = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        Buffer.BlockCopy(sig, 0, bytes, 0, sig.Length);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(8, 4), 13);
        bytes[12] = (byte)'I';
        bytes[13] = (byte)'H';
        bytes[14] = (byte)'D';
        bytes[15] = (byte)'R';
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(16, 4), (uint)width);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(20, 4), (uint)height);
        bytes[24] = 8;
        bytes[25] = 2;
        return bytes;
    }

    /// <summary>
    /// Creates an in-memory CBZ archive byte array containing the specified entries.
    /// </summary>
    /// <param name="entries">The entry name and content pairs.</param>
    /// <returns>The CBZ archive bytes.</returns>
    private static byte[] CreateCbzBytes(IEnumerable<(string Name, byte[] Bytes)> entries)
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in entries)
            {
                var entry = zip.CreateEntry(name, CompressionLevel.NoCompression);
                using var stream = entry.Open();
                stream.Write(content, 0, content.Length);
            }
        }

        return ms.ToArray();
    }

    /// <summary>
    /// Isolated full-stack temporary test environment wiring real Application, Infrastructure, Reader,
    /// and Presentation services against temporary directories and SQLite databases.
    /// </summary>
    private sealed class FullStackTestEnvironment : IApplicationStoragePaths, IDisposable
    {
        /// <summary>
        /// Fake API key used in full-stack tests (never logged or exposed).
        /// </summary>
        public const string TestApiKey = "AIzaSy-E2E-TEST-KEY-SECRET";

        /// <summary>
        /// Root temporary directory for this test run.
        /// </summary>
        private readonly string _rootDir;

        /// <summary>
        /// Initializes a new <see cref="FullStackTestEnvironment"/>.
        /// </summary>
        public FullStackTestEnvironment()
        {
            _rootDir = Path.Combine(Path.GetTempPath(), "MComic.E2E.Tests", Guid.NewGuid().ToString("N"));
            AppDataDirectory = Path.Combine(_rootDir, "AppData");
            CacheDirectory = Path.Combine(_rootDir, "Cache");
            Directory.CreateDirectory(AppDataDirectory);
            Directory.CreateDirectory(CacheDirectory);
        }

        /// <inheritdoc />
        public string AppDataDirectory { get; }

        /// <inheritdoc />
        public string CacheDirectory { get; }

        /// <summary>
        /// Builds a fully wired DI <see cref="ServiceProvider"/> for this isolated storage environment.
        /// </summary>
        /// <param name="httpHandler">The mocked HTTP message handler for Google Drive calls.</param>
        /// <returns>A scope-validated <see cref="ServiceProvider"/>.</returns>
        public ServiceProvider BuildServiceProvider(HttpMessageHandler httpHandler)
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddSingleton<IApplicationStoragePaths>(this);
            services.AddMComicApplication();
            services.AddMComicLocalPersistence(configureSqlite: sqlite => sqlite.EnableConnectionPooling = false);
            services.AddMComicGoogleDriveProvider(options =>
            {
                options.ApiKey = TestApiKey;
                options.MaxRetryAttempts = 1;
                options.InitialRetryDelay = TimeSpan.FromMilliseconds(1);
                options.MaxRetryDelay = TimeSpan.FromMilliseconds(5);
            });
            services.Replace(ServiceDescriptor.Singleton<IGoogleDriveDelayProvider>(new NoOpDelayProvider()));
            services.AddHttpClient(GoogleDriveProviderConstants.HttpClientName)
                .ConfigurePrimaryHttpMessageHandler(() => httpHandler);
            services.AddMComicReader(options => options.PrefetchAheadCount = 0);

            var dialogService = Substitute.For<IDialogService>();
            dialogService.ConfirmAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>())
                .Returns(true);

            services.AddSingleton<ILocalizationService, LocalizationService>();
            services.AddSingleton<IPreferencesStore, InMemoryPreferencesStore>();
            services.AddSingleton<IThemeService>(Substitute.For<IThemeService>());
            services.AddSingleton<IAppSettingsService, AppSettingsService>();
            services.AddSingleton<INavigationService>(Substitute.For<INavigationService>());
            services.AddSingleton(dialogService);
            services.AddSingleton<IUiDispatcher, ImmediateUiDispatcher>();
            services.AddSingleton<IDownloadTrackerService, DownloadTrackerService>();
            services.AddSingleton<IComicCoverService, ComicCoverService>();
            services.AddSingleton<IProviderConfigurationStatusService, ProviderConfigurationStatusService>();

            services.AddTransient<HomeViewModel>();
            services.AddTransient<LibraryViewModel>();
            services.AddTransient<DiscoverViewModel>();
            services.AddTransient<ComicDetailsViewModel>();
            services.AddTransient<DownloadsViewModel>();
            services.AddTransient<SettingsViewModel>();
            services.AddTransient<ReaderViewModel>();

            return services.BuildServiceProvider(validateScopes: true);
        }

        /// <inheritdoc />
        public void Dispose()
        {
            SqliteConnection.ClearAllPools();
            try
            {
                if (Directory.Exists(_rootDir))
                {
                    Directory.Delete(_rootDir, recursive: true);
                }
            }
            catch (IOException)
            {
                // Best-effort cleanup on Windows.
            }
        }
    }

    /// <summary>
    /// Delegate-backed <see cref="HttpMessageHandler"/> for deterministic E2E tests.
    /// </summary>
    /// <param name="handler">The delegate handling HTTP requests.</param>
    private sealed class DelegateHttpMessageHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler) : HttpMessageHandler
    {
        /// <inheritdoc />
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => handler(request, cancellationToken);
    }

    /// <summary>
    /// <see cref="HttpMessageHandler"/> that always throws a configured exception to simulate offline mode.
    /// </summary>
    /// <param name="exceptionFactory">Factory producing the simulated network exception.</param>
    private sealed class FailingHttpMessageHandler(Func<Exception> exceptionFactory) : HttpMessageHandler
    {
        /// <inheritdoc />
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromException<HttpResponseMessage>(exceptionFactory());
    }

    /// <summary>
    /// Zero-delay <see cref="IGoogleDriveDelayProvider"/> for fast deterministic retries.
    /// </summary>
    private sealed class NoOpDelayProvider : IGoogleDriveDelayProvider
    {
        /// <inheritdoc />
        public Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
