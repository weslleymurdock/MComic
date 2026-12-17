namespace MComic.Infrastructure.Storage;

/// <summary>
/// Thread-safe reference-counted tracker of actively used storage file paths.
/// </summary>
public sealed class ActiveStorageResourceTracker : IActiveStorageResourceTracker
{
    /// <summary>
    /// Synchronizes access to the active path reference counts.
    /// </summary>
    private readonly Lock _gate = new();

    /// <summary>
    /// Stores active reference counts keyed by normalized full file path.
    /// </summary>
    private readonly Dictionary<string, int> _activePaths = new(GetPathComparer());

    /// <inheritdoc />
    public IDisposable Acquire(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        var normalized = NormalizePath(filePath);

        lock (_gate)
        {
            _activePaths.TryGetValue(normalized, out var count);
            _activePaths[normalized] = count + 1;
        }

        return new ActivePathLease(this, normalized);
    }

    /// <inheritdoc />
    public bool IsActive(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            return false;
        }

        var normalized = NormalizePath(filePath);
        lock (_gate)
        {
            return _activePaths.TryGetValue(normalized, out var count) && count > 0;
        }
    }

    /// <summary>
    /// Decrements the reference count for a previously acquired file path.
    /// </summary>
    /// <param name="normalizedPath">The normalized absolute file path.</param>
    private void Release(string normalizedPath)
    {
        lock (_gate)
        {
            if (!_activePaths.TryGetValue(normalizedPath, out var count))
            {
                return;
            }

            if (count <= 1)
            {
                _activePaths.Remove(normalizedPath);
            }
            else
            {
                _activePaths[normalizedPath] = count - 1;
            }
        }
    }

    /// <summary>
    /// Normalizes a file path to its canonical absolute form.
    /// </summary>
    /// <param name="filePath">The file path to normalize.</param>
    /// <returns>The normalized absolute path.</returns>
    private static string NormalizePath(string filePath) => Path.GetFullPath(filePath.Trim());

    /// <summary>
    /// Returns the appropriate path string comparer for the current operating system.
    /// </summary>
    /// <returns>Case-insensitive comparer on Windows/macOS and ordinal comparer on Linux.</returns>
    private static StringComparer GetPathComparer()
    {
        return OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
            ? StringComparer.OrdinalIgnoreCase
            : StringComparer.Ordinal;
    }

    /// <summary>
    /// Disposable lease releasing a single active path reference on disposal.
    /// </summary>
    /// <param name="owner">The owning tracker.</param>
    /// <param name="normalizedPath">The normalized active file path.</param>
    private sealed class ActivePathLease(
        ActiveStorageResourceTracker owner,
        string normalizedPath) : IDisposable
    {
        /// <summary>
        /// Tracks whether this lease has already been disposed.
        /// </summary>
        private int _disposed;

        /// <inheritdoc />
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                owner.Release(normalizedPath);
            }
        }
    }
}
