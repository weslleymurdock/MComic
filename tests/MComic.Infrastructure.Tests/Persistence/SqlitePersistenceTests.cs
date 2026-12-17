using MComic.Application.Abstractions.Persistence;
using MComic.Application.Contracts;
using MComic.Application.Exceptions;
using MComic.Application.Services;
using MComic.Domain.Entities;
using MComic.Domain.Enums;
using MComic.Domain.ValueObjects;
using MComic.Infrastructure.Persistence.Sqlite;
using MComic.Infrastructure.Storage;
using MComic.Infrastructure.Tests.TestHelpers;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace MComic.Infrastructure.Tests.Persistence;

/// <summary>
/// Verifies SQLite initialization, schema versioning, migrations, repository CRUD,
/// relationship consistency, concurrency, and failure handling.
/// </summary>
public sealed class SqlitePersistenceTests
{
    /// <summary>
    /// Fixed reference timestamp for deterministic persistence tests.
    /// </summary>
    private static readonly DateTimeOffset BaseTime = new(2026, 6, 15, 14, 30, 0, TimeSpan.Zero);

    /// <summary>
    /// Verifies that database initialization creates the database file under <c>Database/mcomic.db</c>
    /// and sets the schema version to 1.
    /// </summary>
    [Fact]
    public async Task Initialize_CreatesDatabaseAndSetsSchemaVersion()
    {
        using var scope = new TempStorageTestScope();
        await using var provider = scope.BuildServiceProvider();

        var initializer = provider.GetRequiredService<ISqliteDatabaseInitializer>();
        var directoryResolver = provider.GetRequiredService<IStorageDirectoryResolver>();
        var ct = TestContext.Current.CancellationToken;

        await initializer.EnsureInitializedAsync(ct);

        Assert.True(File.Exists(directoryResolver.DatabaseFilePath));
        Assert.Equal(Path.Combine(scope.AppDataDirectory, "Database", "mcomic.db"), directoryResolver.DatabaseFilePath);
        Assert.Equal(1, initializer.LatestSchemaVersion);
        Assert.Equal(1, await initializer.GetSchemaVersionAsync(ct));
    }

    /// <summary>
    /// Verifies that concurrent database initialization calls succeed safely without race errors.
    /// </summary>
    [Fact]
    public async Task Initialize_ConcurrentCalls_AreThreadSafe()
    {
        using var scope = new TempStorageTestScope();
        await using var provider = scope.BuildServiceProvider();

        var initializer = provider.GetRequiredService<ISqliteDatabaseInitializer>();
        var ct = TestContext.Current.CancellationToken;

        var tasks = Enumerable.Range(0, 12)
            .Select(_ => Task.Run(() => initializer.EnsureInitializedAsync(ct), ct))
            .ToArray();

        await Task.WhenAll(tasks);

        Assert.Equal(1, await initializer.GetSchemaVersionAsync(ct));
    }

    /// <summary>
    /// Verifies that full comic metadata, references, series placement, pages, favorite status,
    /// and reading progress persist and survive database reopening.
    /// </summary>
    [Fact]
    public async Task ComicLibraryRepository_PersistsFullComicAndSurvivesReopen()
    {
        using var scope = new TempStorageTestScope();
        var ct = TestContext.Current.CancellationToken;

        var comic = CreateRichComic("comic-rich-1");

        await using (var provider1 = scope.BuildServiceProvider())
        {
            var repo1 = provider1.GetRequiredService<IComicLibraryRepository>();
            await repo1.SaveComicAsync(comic, ct);
        }

        await using (var provider2 = scope.BuildServiceProvider())
        {
            var repo2 = provider2.GetRequiredService<IComicLibraryRepository>();
            var reloaded = await repo2.GetComicByIdAsync(comic.Id, ct);

            Assert.NotNull(reloaded);
            Assert.Equal(comic.Id, reloaded.Id);
            Assert.Equal(comic.Title, reloaded.Title);
            Assert.Equal(comic.Description, reloaded.Description);
            Assert.Equal(comic.ContentReference, reloaded.ContentReference);
            Assert.Equal(comic.CoverReference, reloaded.CoverReference);
            Assert.Equal(comic.FileInfo, reloaded.FileInfo);
            Assert.Equal(comic.Format, reloaded.Format);
            Assert.Equal(comic.SeriesId, reloaded.SeriesId);
            Assert.Equal(comic.VolumeNumber, reloaded.VolumeNumber);
            Assert.Equal(comic.IssueNumber, reloaded.IssueNumber);
            Assert.Equal(comic.ReadingOrder, reloaded.ReadingOrder);
            Assert.Equal(comic.Metadata, reloaded.Metadata);
            Assert.Equal(comic.IsFavorite, reloaded.IsFavorite);
            Assert.Equal(comic.CreatedAt, reloaded.CreatedAt);
            Assert.Equal(comic.UpdatedAt, reloaded.UpdatedAt);
            Assert.Equal(comic.Pages.Count, reloaded.Pages.Count);
            Assert.Equal(comic.Pages[0], reloaded.Pages[0]);
            Assert.Equal(comic.Pages[1], reloaded.Pages[1]);
            Assert.Equal(comic.ReadingProgress.CurrentPageIndex, reloaded.ReadingProgress.CurrentPageIndex);
            Assert.Equal(comic.ReadingProgress.LastPosition, reloaded.ReadingProgress.LastPosition);
            Assert.Equal(comic.ReadingProgress.ReadingDirection, reloaded.ReadingProgress.ReadingDirection);
            Assert.Equal(comic.ReadingProgress.IsCompleted, reloaded.ReadingProgress.IsCompleted);
            Assert.Equal(comic.ReadingProgress.HasStarted, reloaded.ReadingProgress.HasStarted);
            Assert.Equal(comic.ReadingProgress.LastUpdatedAt, reloaded.ReadingProgress.LastUpdatedAt);
        }
    }

    /// <summary>
    /// Verifies that collections, collection memberships, and provider source references persist
    /// and that updating a comic does not destroy its collection relationships.
    /// </summary>
    [Fact]
    public async Task ComicLibraryRepository_PersistsCollectionsAndPreservesRelationshipsOnComicUpdate()
    {
        using var scope = new TempStorageTestScope();
        await using var provider = scope.BuildServiceProvider();
        var repo = provider.GetRequiredService<IComicLibraryRepository>();
        var ct = TestContext.Current.CancellationToken;

        var comic1 = CreateRichComic("comic-1");
        var comic2 = CreateRichComic("comic-2");
        await repo.SaveComicAsync(comic1, ct);
        await repo.SaveComicAsync(comic2, ct);

        var collection = new ComicCollection(
            CollectionId.Create("col-1"),
            "Sci-Fi Classics",
            "Public folder collection",
            new ProviderContentReference("google-drive", "folder-xyz", new Uri("https://drive.google.com/drive/folders/folder-xyz")));
        collection.AddComic(comic2.Id);
        collection.AddComic(comic1.Id);

        await repo.SaveCollectionAsync(collection, ct);

        // Update comic1 details and favorite state; relationship in collection_comics must remain intact.
        comic1.UpdateDetails("Updated Title", "Updated description", BaseTime.AddHours(2));
        comic1.UnmarkAsFavorite(BaseTime.AddHours(2));
        await repo.SaveComicAsync(comic1, ct);

        var reloadedCollection = await repo.GetCollectionByIdAsync(collection.Id, ct);
        Assert.NotNull(reloadedCollection);
        Assert.Equal("Sci-Fi Classics", reloadedCollection.Name);
        Assert.Equal("Public folder collection", reloadedCollection.Description);
        Assert.Equal(collection.SourceReference, reloadedCollection.SourceReference);
        Assert.Equal([comic2.Id, comic1.Id], reloadedCollection.ComicIds);

        var allCollections = await repo.GetCollectionsAsync(ct);
        Assert.Single(allCollections);

        // Verify duplicate prevention: saving same comic multiple times keeps exactly 2 comics.
        await repo.SaveComicAsync(comic1, ct);
        var allComics = await repo.GetAllComicsAsync(ct);
        Assert.Equal(2, allComics.Count);
    }

    /// <summary>
    /// Verifies favorite queries and toggling through <see cref="IFavoriteService"/> against SQLite.
    /// </summary>
    [Fact]
    public async Task FavoritePersistence_QueriesAndTogglesFavoritesAccurately()
    {
        using var scope = new TempStorageTestScope();
        var clock = new FakeDateTimeProvider(BaseTime);
        await using var provider = scope.BuildServiceProvider(clock);

        var repo = provider.GetRequiredService<IComicLibraryRepository>();
        var favoriteService = provider.GetRequiredService<IFavoriteService>();
        var ct = TestContext.Current.CancellationToken;

        var comicA = CreateBasicComic("comic-a", "Alpha");
        var comicB = CreateBasicComic("comic-b", "Beta");
        await repo.SaveComicAsync(comicA, ct);
        await repo.SaveComicAsync(comicB, ct);

        await favoriteService.SetFavoriteAsync(new SetFavoriteRequest("comic-b", true), ct);

        var favorites = await favoriteService.GetFavoritesAsync(ct);
        Assert.Single(favorites);
        Assert.Equal("comic-b", favorites[0].Id);
        Assert.True(favorites[0].IsFavorite);

        await favoriteService.SetFavoriteAsync(new SetFavoriteRequest("comic-b", false), ct);
        Assert.Empty(await favoriteService.GetFavoritesAsync(ct));
    }

    /// <summary>
    /// Verifies reading progress persistence through both <see cref="IReadingProgressRepository"/>
    /// and <see cref="IReadingProgressService"/>, including completion and reset across restarts.
    /// </summary>
    [Fact]
    public async Task ReadingProgressRepository_PersistsUpdatesCompletionAndResetAcrossReopen()
    {
        using var scope = new TempStorageTestScope();
        var clock = new FakeDateTimeProvider(BaseTime);
        var ct = TestContext.Current.CancellationToken;

        var comic = CreateBasicComic("comic-progress", "Progress Test", pageCount: 20);

        await using (var provider1 = scope.BuildServiceProvider(clock))
        {
            var repo = provider1.GetRequiredService<IComicLibraryRepository>();
            var progressService = provider1.GetRequiredService<IReadingProgressService>();
            await repo.SaveComicAsync(comic, ct);

            clock.CurrentUtcNow = BaseTime.AddMinutes(10);
            var updated = await progressService.UpdateProgressAsync(
                new UpdateReadingProgressRequest("comic-progress", PageIndex: 7, LastPosition: 0.45, ReadingDirection: ReadingDirection.RightToLeft),
                ct);

            Assert.Equal(7, updated.CurrentPageIndex);
            Assert.Equal(0.45, updated.LastPosition);
            Assert.Equal(ReadingDirection.RightToLeft, updated.ReadingDirection);
            Assert.True(updated.HasStarted);
            Assert.False(updated.IsCompleted);
        }

        await using (var provider2 = scope.BuildServiceProvider(clock))
        {
            var progressRepo = provider2.GetRequiredService<IReadingProgressRepository>();
            var progressService = provider2.GetRequiredService<IReadingProgressService>();

            var loaded = await progressRepo.GetByComicIdAsync(comic.Id, ct);
            Assert.NotNull(loaded);
            Assert.Equal(7, loaded.CurrentPageIndex);
            Assert.Equal(0.45, loaded.LastPosition);
            Assert.Equal(ReadingDirection.RightToLeft, loaded.ReadingDirection);
            Assert.Equal(BaseTime.AddMinutes(10), loaded.LastUpdatedAt);

            clock.CurrentUtcNow = BaseTime.AddMinutes(30);
            var completed = await progressService.MarkAsCompletedAsync("comic-progress", ct);
            Assert.True(completed.IsCompleted);
            Assert.Equal(19, completed.CurrentPageIndex);

            clock.CurrentUtcNow = BaseTime.AddMinutes(45);
            var reset = await progressService.ResetProgressAsync("comic-progress", ct);
            Assert.False(reset.IsCompleted);
            Assert.False(reset.HasStarted);
            Assert.Equal(0, reset.CurrentPageIndex);
        }
    }

    /// <summary>
    /// Verifies that schema upgrades run pending migrations in order inside transactions
    /// and that a failing migration rolls back cleanly without advancing <c>user_version</c>.
    /// </summary>
    [Fact]
    public async Task Migrations_UpgradeSequentiallyAndRollbackOnFailure()
    {
        using var scope = new TempStorageTestScope();
        var ct = TestContext.Current.CancellationToken;

        // First initialize to v1.
        await using (var provider1 = scope.BuildServiceProvider())
        {
            var init1 = provider1.GetRequiredService<ISqliteDatabaseInitializer>();
            await init1.EnsureInitializedAsync(ct);
            Assert.Equal(1, await init1.GetSchemaVersionAsync(ct));
        }

        // Attempt a failing v2 migration: must rollback and keep user_version at 1.
        await using (var failingProvider = scope.BuildServiceProvider(configureServices: services =>
        {
            services.AddSingleton<ISqliteSchemaMigration>(new FailingMigration(targetVersion: 2));
        }))
        {
            var failingInit = failingProvider.GetRequiredService<ISqliteDatabaseInitializer>();
            await Assert.ThrowsAsync<PersistenceException>(() => failingInit.EnsureInitializedAsync(ct));
            Assert.Equal(1, await failingInit.GetSchemaVersionAsync(ct));
        }

        // Now apply a valid v2 migration: must succeed and advance user_version to 2.
        await using (var upgradeProvider = scope.BuildServiceProvider(configureServices: services =>
        {
            services.AddSingleton<ISqliteSchemaMigration>(new SampleV2Migration());
        }))
        {
            var upgradeInit = upgradeProvider.GetRequiredService<ISqliteDatabaseInitializer>();
            await upgradeInit.EnsureInitializedAsync(ct);
            Assert.Equal(2, await upgradeInit.GetSchemaVersionAsync(ct));
        }
    }

    /// <summary>
    /// Verifies that opening a database with a future/incompatible <c>user_version</c> throws
    /// <see cref="PersistenceException"/> explicitly without modifying or discarding user data.
    /// </summary>
    [Fact]
    public async Task Initialize_IncompatibleFutureSchemaVersion_ThrowsWithoutDeletingData()
    {
        using var scope = new TempStorageTestScope();
        var ct = TestContext.Current.CancellationToken;

        await using (var provider1 = scope.BuildServiceProvider())
        {
            var repo = provider1.GetRequiredService<IComicLibraryRepository>();
            await repo.SaveComicAsync(CreateBasicComic("comic-keep", "Keep Me"), ct);

            var factory = provider1.GetRequiredService<ISqliteConnectionFactory>();
            await using var conn = await factory.OpenConnectionAsync(ct);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "PRAGMA user_version = 99;";
            await cmd.ExecuteNonQueryAsync(ct);
        }

        await using (var provider2 = scope.BuildServiceProvider())
        {
            var initializer = provider2.GetRequiredService<ISqliteDatabaseInitializer>();
            var ex = await Assert.ThrowsAsync<PersistenceException>(() => initializer.EnsureInitializedAsync(ct));
            Assert.Contains("99", ex.Message, StringComparison.Ordinal);

            // Confirm the database file still exists and was not deleted or reset.
            var resolver = provider2.GetRequiredService<IStorageDirectoryResolver>();
            Assert.True(File.Exists(resolver.DatabaseFilePath));
            Assert.Equal(99, await initializer.GetSchemaVersionAsync(ct));
        }
    }

    /// <summary>
    /// Verifies that a corrupted non-SQLite database file produces <see cref="PersistenceException"/>
    /// and preserves the file bytes rather than silently discarding user data.
    /// </summary>
    [Fact]
    public async Task Initialize_CorruptedDatabaseFile_ThrowsPersistenceExceptionAndPreservesFile()
    {
        using var scope = new TempStorageTestScope();
        var ct = TestContext.Current.CancellationToken;

        var dbDir = Path.Combine(scope.AppDataDirectory, "Database");
        Directory.CreateDirectory(dbDir);
        var dbPath = Path.Combine(dbDir, "mcomic.db");
        var corruptBytes = "THIS IS NOT A VALID SQLITE DATABASE FILE"u8.ToArray();
        await File.WriteAllBytesAsync(dbPath, corruptBytes, ct);

        await using var provider = scope.BuildServiceProvider();
        var initializer = provider.GetRequiredService<ISqliteDatabaseInitializer>();

        await Assert.ThrowsAsync<PersistenceException>(() => initializer.EnsureInitializedAsync(ct));

        // Corrupted file must not be silently deleted or overwritten.
        Assert.True(File.Exists(dbPath));
        Assert.Equal(corruptBytes, await File.ReadAllBytesAsync(dbPath, ct));
    }

    /// <summary>
    /// Creates a richly populated <see cref="ComicBook"/> exercising metadata, cover, pages, series, favorite, and progress fields.
    /// </summary>
    /// <param name="id">The comic identifier.</param>
    /// <returns>A configured <see cref="ComicBook"/>.</returns>
    private static ComicBook CreateRichComic(string id)
    {
        var metadata = new ComicMetadata(
            writers: ["Alan Moore", "Neil Gaiman"],
            artists: ["Dave Gibbons"],
            publisher: "DC Comics",
            publishedDate: new DateOnly(1986, 9, 1),
            language: "en-US",
            summary: "A classic graphic novel.",
            genres: ["Superhero", "Mystery"],
            tags: ["classic", "offline"]);

        var comic = new ComicBook(
            ComicId.Create(id),
            "Watchmen #1",
            new ProviderContentReference("google-drive", $"file-{id}", new Uri($"https://drive.google.com/file/d/file-{id}/view")),
            new ComicFileInfo("watchmen-01.cbz", ComicFormat.Cbz, 12_345_678, "application/vnd.comicbook+zip", "sha256:abc123"),
            BaseTime,
            description: "First issue",
            coverReference: new ProviderContentReference("google-drive", $"cover-{id}", new Uri($"https://drive.google.com/file/d/cover-{id}/view")),
            declaredPageCount: 2,
            metadata: metadata);

        comic.AssignToSeries(SeriesId.Create("series-watchmen"), volumeNumber: 1, issueNumber: "1", readingOrder: 0, BaseTime.AddMinutes(1));
        comic.SetPages(
            [
                new ComicPage(0, "001.jpg", 1200, 1800, new ProviderContentReference("google-drive", "page-0")),
                new ComicPage(1, "002.jpg", 1200, 1800),
            ],
            BaseTime.AddMinutes(2));
        comic.UpdateReadingProgress(0, 0.5, BaseTime.AddMinutes(5), ReadingDirection.LeftToRight);
        comic.MarkAsFavorite(BaseTime.AddMinutes(10));

        return comic;
    }

    /// <summary>
    /// Creates a minimal <see cref="ComicBook"/> for repository tests.
    /// </summary>
    /// <param name="id">The comic identifier.</param>
    /// <param name="title">The comic title.</param>
    /// <param name="pageCount">The declared page count.</param>
    /// <returns>A configured <see cref="ComicBook"/>.</returns>
    private static ComicBook CreateBasicComic(string id, string title, int pageCount = 10)
    {
        return new ComicBook(
            ComicId.Create(id),
            title,
            new ProviderContentReference("google-drive", $"file-{id}"),
            new ComicFileInfo($"{id}.cbz", ComicFormat.Cbz, 1024),
            BaseTime,
            declaredPageCount: pageCount);
    }

    /// <summary>
    /// Test migration that creates a table and then intentionally fails SQL execution to verify transaction rollback.
    /// </summary>
    /// <param name="targetVersion">The target schema version.</param>
    private sealed class FailingMigration(int targetVersion) : ISqliteSchemaMigration
    {
        /// <inheritdoc />
        public int TargetVersion => targetVersion;

        /// <inheritdoc />
        public string Description => "Intentional failing migration for rollback verification.";

        /// <inheritdoc />
        public async Task ApplyAsync(
            SqliteConnection connection,
            SqliteTransaction transaction,
            CancellationToken cancellationToken)
        {
            await using var cmd = connection.CreateCommand();
            cmd.Transaction = transaction;
            cmd.CommandText = "CREATE TABLE temp_rollback_test (id INTEGER); SELECT * FROM non_existent_table_xyz;";
            await cmd.ExecuteNonQueryAsync(cancellationToken);
        }
    }

    /// <summary>
    /// Test migration v2 verifying sequential schema upgrades.
    /// </summary>
    private sealed class SampleV2Migration : ISqliteSchemaMigration
    {
        /// <inheritdoc />
        public int TargetVersion => 2;

        /// <inheritdoc />
        public string Description => "Add sample v2 verification table.";

        /// <inheritdoc />
        public async Task ApplyAsync(
            SqliteConnection connection,
            SqliteTransaction transaction,
            CancellationToken cancellationToken)
        {
            await using var cmd = connection.CreateCommand();
            cmd.Transaction = transaction;
            cmd.CommandText = "CREATE TABLE IF NOT EXISTS v2_marker (id INTEGER PRIMARY KEY);";
            await cmd.ExecuteNonQueryAsync(cancellationToken);
        }
    }
}
