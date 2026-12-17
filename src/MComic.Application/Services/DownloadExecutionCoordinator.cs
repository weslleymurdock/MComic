using System.Collections.Concurrent;
using MComic.Application.Abstractions.Storage;
using MComic.Domain.Exceptions;
using MComic.Domain.ValueObjects;

namespace MComic.Application.Services;

/// <summary>
/// Coordinates per-comic download leases and bounded global download concurrency in memory so duplicate
/// concurrent downloads of the same comic book are serialized safely and total simultaneous downloads
/// remain bounded without leaking synchronization primitives.
/// </summary>
/// <param name="maxConcurrentDownloads">The maximum number of distinct comics allowed to download simultaneously.</param>
public sealed class DownloadExecutionCoordinator(
    int maxConcurrentDownloads = DownloadExecutionCoordinator.DefaultMaxConcurrentDownloads) : IDownloadExecutionCoordinator
{
    /// <summary>
    /// Default maximum number of distinct comics permitted to download concurrently.
    /// </summary>
    public const int DefaultMaxConcurrentDownloads = 3;

    /// <summary>
    /// Bounds the total number of distinct comics actively downloading at the same time.
    /// </summary>
    private readonly SemaphoreSlim _globalConcurrencyGate = CreateGlobalGate(maxConcurrentDownloads);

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

    /// <summary>
    /// Gets the configured maximum number of concurrent downloads permitted across distinct comics.
    /// </summary>
    public int MaxConcurrentDownloads { get; } = ValidateConcurrencyLimit(maxConcurrentDownloads);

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

        var acquiredPerComic = false;
        try
        {
            await entry.Semaphore.WaitAsync(cancellationToken).ConfigureAwait(false);
            acquiredPerComic = true;

            await _globalConcurrencyGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            ReleaseReference(key, entry, releaseSemaphore: acquiredPerComic, releaseGlobalSlot: false);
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
    /// Validates the configured maximum concurrent download limit.
    /// </summary>
    /// <param name="limit">The requested concurrency limit.</param>
    /// <returns>The validated positive concurrency limit.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="limit"/> is less than 1.</exception>
    private static int ValidateConcurrencyLimit(int limit)
    {
        if (limit < 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(limit),
                limit,
                "Maximum concurrent downloads must be at least 1.");
        }

        return limit;
    }

    /// <summary>
    /// Creates the global concurrency semaphore after validating the configured limit.
    /// </summary>
    /// <param name="limit">The requested concurrency limit.</param>
    /// <returns>A configured <see cref="SemaphoreSlim"/>.</returns>
    private static SemaphoreSlim CreateGlobalGate(int limit)
    {
        var validated = ValidateConcurrencyLimit(limit);
        return new SemaphoreSlim(validated, validated);
    }

    /// <summary>
    /// Releases a held lease and removes the lock entry when no callers remain.
    /// </summary>
    /// <param name="key">The normalized comic identifier key.</param>
    /// <param name="entry">The lock entry to decrement.</param>
    /// <param name="releaseSemaphore"><see langword="true"/> if the per-comic semaphore was acquired and must be released.</param>
    /// <param name="releaseGlobalSlot"><see langword="true"/> if the global concurrency slot was acquired and must be released.</param>
    private void ReleaseReference(string key, LockEntry entry, bool releaseSemaphore, bool releaseGlobalSlot)
    {
        if (releaseGlobalSlot)
        {
            _globalConcurrencyGate.Release();
        }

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
                owner.ReleaseReference(key, entry, releaseSemaphore: true, releaseGlobalSlot: true);
            }
        }
    }
}
