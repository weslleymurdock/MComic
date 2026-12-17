namespace MComic.Application.Abstractions.Storage;

/// <summary>
/// Tracks storage and cache file paths currently in active use by downloads, local reads, or reader sessions
/// so cache cleanup and maintenance routines never delete active files.
/// </summary>
public interface IStorageResourceLeaseTracker
{
    /// <summary>
    /// Registers an active lease for the specified file path until the returned handle is disposed.
    /// </summary>
    /// <param name="filePath">The absolute file path to mark as active.</param>
    /// <returns>A disposable lease releasing the active mark when disposed.</returns>
    IDisposable Acquire(string filePath);

    /// <summary>
    /// Determines whether the specified file path currently has one or more active leases.
    /// </summary>
    /// <param name="filePath">The absolute file path to check.</param>
    /// <returns><see langword="true"/> if the file is actively in use; otherwise, <see langword="false"/>.</returns>
    bool IsActive(string filePath);
}
