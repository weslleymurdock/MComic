using MComic.Application.Abstractions.Storage;

namespace MComic.Infrastructure.Storage;

/// <summary>
/// Provides default non-MAUI application storage paths backed by the operating system's
/// local application data and temporary directories for standalone hosts and diagnostics.
/// </summary>
public sealed class DefaultApplicationStoragePaths : IApplicationStoragePaths
{
    /// <summary>
    /// Initializes a new <see cref="DefaultApplicationStoragePaths"/> instance using standard OS directories.
    /// </summary>
    public DefaultApplicationStoragePaths()
    {
        var baseLocalData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(baseLocalData))
        {
            baseLocalData = Path.GetTempPath();
        }

        AppDataDirectory = Path.Combine(baseLocalData, "MComic");
        CacheDirectory = Path.Combine(Path.GetTempPath(), "MComic", "Cache");
    }

    /// <inheritdoc />
    public string AppDataDirectory { get; }

    /// <inheritdoc />
    public string CacheDirectory { get; }
}
