using MComic.Application.Abstractions.Storage;

namespace MComic.Reader.Caching;

/// <summary>
/// Fallback in-memory <see cref="IStorageResourceLeaseTracker"/> registered via <c>TryAddSingleton</c>
/// when <c>MComic.Reader</c> is hosted standalone without <c>MComic.Infrastructure</c>.
/// </summary>
internal sealed class FallbackStorageResourceLeaseTracker : IStorageResourceLeaseTracker
{
    /// <summary>
    /// Synchronizes access to active lease reference counts.
    /// </summary>
    private readonly Lock _gate = new();

    /// <summary>
    /// Stores reference counts keyed by normalized absolute path.
    /// </summary>
    private readonly Dictionary<string, int> _activePaths = new(
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
            ? StringComparer.OrdinalIgnoreCase
            : StringComparer.Ordinal);

    /// <inheritdoc />
    public IDisposable Acquire(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        var normalized = Path.GetFullPath(filePath.Trim());

        lock (_gate)
        {
            _activePaths.TryGetValue(normalized, out var count);
            _activePaths[normalized] = count + 1;
        }

        return new Lease(this, normalized);
    }

    /// <inheritdoc />
    public bool IsActive(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            return false;
        }

        var normalized = Path.GetFullPath(filePath.Trim());
        lock (_gate)
        {
            return _activePaths.TryGetValue(normalized, out var count) && count > 0;
        }
    }

    /// <summary>
    /// Decrements the reference count for a leased path.
    /// </summary>
    /// <param name="normalizedPath">The normalized absolute path.</param>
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
    /// Disposable handle releasing a single active path lease.
    /// </summary>
    /// <param name="owner">The owning lease tracker.</param>
    /// <param name="normalizedPath">The normalized file path.</param>
    private sealed class Lease(
        FallbackStorageResourceLeaseTracker owner,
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
