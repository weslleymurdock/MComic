using MComic.Application.Abstractions.Common;
using MComic.Application.Abstractions.Storage;
using MComic.Application.DependencyInjection;
using MComic.Infrastructure.DependencyInjection;
using MComic.Infrastructure.Persistence.Sqlite;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace MComic.Infrastructure.Tests.TestHelpers;

/// <summary>
/// Provides an isolated temporary directory tree implementing <see cref="IApplicationStoragePaths"/>
/// for deterministic persistence, storage, download, and cache tests.
/// </summary>
internal sealed class TempStorageTestScope : IApplicationStoragePaths, IDisposable
{
    /// <summary>
    /// Stores the root temporary folder created for this test instance.
    /// </summary>
    private readonly string _rootDirectory;

    /// <summary>
    /// Initializes a new <see cref="TempStorageTestScope"/> with unique temporary data and cache directories.
    /// </summary>
    public TempStorageTestScope()
    {
        _rootDirectory = Path.Combine(
            Path.GetTempPath(),
            "MComic.Tests",
            Guid.NewGuid().ToString("N"));

        AppDataDirectory = Path.Combine(_rootDirectory, "AppData");
        CacheDirectory = Path.Combine(_rootDirectory, "Cache");

        Directory.CreateDirectory(AppDataDirectory);
        Directory.CreateDirectory(CacheDirectory);
    }

    /// <inheritdoc />
    public string AppDataDirectory { get; }

    /// <inheritdoc />
    public string CacheDirectory { get; }

    /// <summary>
    /// Builds a scoped-validated <see cref="ServiceProvider"/> wired with Application and Infrastructure services
    /// targeting this temporary storage scope.
    /// </summary>
    /// <param name="clock">An optional deterministic clock override.</param>
    /// <param name="configureServices">An optional delegate to register additional or overridden test services.</param>
    /// <returns>A configured <see cref="ServiceProvider"/>.</returns>
    public ServiceProvider BuildServiceProvider(
        IDateTimeProvider? clock = null,
        Action<IServiceCollection>? configureServices = null)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IApplicationStoragePaths>(this);

        if (clock is not null)
        {
            services.AddSingleton(clock);
        }

        services.AddMComicApplication();
        services.AddMComicLocalPersistence(configureSqlite: options =>
        {
            options.EnableConnectionPooling = false;
        });
        services.AddMComicGoogleDriveProvider(options => options.ApiKey = "unit-test-key");

        configureServices?.Invoke(services);
        return services.BuildServiceProvider(validateScopes: true);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        SqliteConnection.ClearAllPools();

        try
        {
            if (Directory.Exists(_rootDirectory))
            {
                Directory.Delete(_rootDirectory, recursive: true);
            }
        }
        catch (IOException)
        {
            // Best-effort temp cleanup on Windows if an OS handle is still settling.
        }
    }
}

/// <summary>
/// Controllable <see cref="IDateTimeProvider"/> test double for deterministic timestamp assertions.
/// </summary>
/// <param name="initialUtcNow">The initial UTC timestamp.</param>
internal sealed class FakeDateTimeProvider(DateTimeOffset initialUtcNow) : IDateTimeProvider
{
    /// <summary>
    /// Gets or sets the current UTC timestamp returned by <see cref="UtcNow"/>.
    /// </summary>
    public DateTimeOffset CurrentUtcNow { get; set; } = initialUtcNow;

    /// <inheritdoc />
    public DateTimeOffset UtcNow => CurrentUtcNow;
}
