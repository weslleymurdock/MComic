using MComic.Application.Abstractions.Storage;

namespace MComic.Storage;

/// <summary>
/// Resolves platform-provided private application data and cache directories using .NET MAUI's
/// <see cref="FileSystem"/> APIs while keeping the Infrastructure layer decoupled from MAUI.
/// </summary>
public sealed class MauiApplicationStoragePaths : IApplicationStoragePaths
{
    /// <inheritdoc />
    public string AppDataDirectory => FileSystem.Current.AppDataDirectory;

    /// <inheritdoc />
    public string CacheDirectory => FileSystem.Current.CacheDirectory;
}
