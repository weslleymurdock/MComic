namespace MComic.Application.Abstractions.Storage;

/// <summary>
/// Resolves platform-provided private application storage directories without coupling
/// non-UI layers to platform-specific frameworks such as .NET MAUI.
/// </summary>
public interface IApplicationStoragePaths
{
    /// <summary>
    /// Gets the absolute path to the platform-provided private application data directory.
    /// </summary>
    string AppDataDirectory { get; }

    /// <summary>
    /// Gets the absolute path to the platform-provided application cache directory.
    /// </summary>
    string CacheDirectory { get; }
}
