using System.Collections.Concurrent;
using MComic.Application.Abstractions.Storage;
using MComic.Domain.Exceptions;
using MComic.Domain.ValueObjects;

namespace MComic.Application.Services;

/// <summary>
/// Coordinates per-comic download leases in memory so duplicate concurrent downloads of the same
/// comic book are serialized safely without leaking synchronization primitives.
/// </summary>
public sealed class DownloadExecutionCoordinator : IDownloadExecutionCoordinator
{
    /// <summary>
    /// Synchronizes creation and removal of per-comic semaphore entries.
    /// </summary>
    private readonly Lock _gate = new();

    /// <summary>
    /// Tracks active and waiting download locks keyed by normalized comic identifier.
    /// </summary>
    private readonly Dictionary<string, LockEntry> _locks = new(StringComparer.Ordinal);

    /// <summary>
    /// Tracks comic identifiers that currently hold an active download lease.
    /// </summary>
    private readonly ConcurrentDictionary<string, byte> _activeDownloads = new(StringComparer.Ordinal);

    /// <inheritdoc />
    public async Task<IDisposable> AcquireAsync(ComicId comicId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(comicId.Value))
        {
            throw new DomainValidationException(
                "Comic identifier must be initialized.",
                nameof(comicId));
        }

        cancellationToken.ThrowIfCancellationRequested();

        var key = comicId.Value;
        LockEntry entry;
        lock (_gate)
        {
            if (!_locks.TryGetValue(key, out entry!))
            {
                entry = new LockEntry();
                _locks[key] = entry;
            }

            entry.RefCount++;
        }

        try
        {
            await entry.Semaphore.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            ReleaseReference(key, entry, releaseSemaphore: false);
            throw;
        }

        _activeDownloads[key] = 0;
        return new DownloadLease(this, key, entry);
    }

    /// <inheritdoc />
    public bool IsDownloadActive(ComicId comicId)
    {
        return !string.IsNullOrWhiteSpace(comicId.Value) &&
               _activeDownloads.ContainsKey(comicId.Value);
    }

    /// <summary>
    /// Releases a held lease and removes the lock entry when no callers remain.
    /// </summary>
    /// <param name="key">The normalized comic identifier key.</param>
    /// <param name="entry">The lock entry to decrement.</param>
    /// <param name="releaseSemaphore"><see langword="true"/> if the semaphore was acquired and must be released.</param>
    private void ReleaseReference(string key, LockEntry entry, bool releaseSemaphore)
    {
        if (releaseSemaphore)
        {
            _activeDownloads.TryRemove(key, out _);
            entry.Semaphore.Release();
        }

        lock (_gate)
        {
            entry.RefCount--;
            if (entry.RefCount == 0 && _locks.TryGetValue(key, out var existing) && ReferenceEquals(existing, entry))
            {
                _locks.Remove(key);
                entry.Semaphore.Dispose();
            }
        }
    }

    /// <summary>
    /// Holds a per-comic semaphore and active waiter reference count.
    /// </summary>
    private sealed class LockEntry
    {
        /// <summary>
        /// Gets the semaphore serializing downloads for a single comic book.
        /// </summary>
        public SemaphoreSlim Semaphore { get; } = new(1, 1);

        /// <summary>
        /// Gets or sets the number of active holders and waiters referencing this entry.
        /// </summary>
        public int RefCount { get; set; }
    }

    /// <summary>
    /// Represents an acquired per-comic download lease that releases on disposal.
    /// </summary>
    /// <param name="owner">The owning coordinator.</param>
    /// <param name="key">The comic identifier key.</param>
    /// <param name="entry">The associated lock entry.</param>
    private sealed class DownloadLease(
        DownloadExecutionCoordinator owner,
        string key,
        LockEntry entry) : IDisposable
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
                owner.ReleaseReference(key, entry, releaseSemaphore: true);
            }
        }
    }
}
