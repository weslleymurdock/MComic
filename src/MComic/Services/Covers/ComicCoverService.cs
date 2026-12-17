using System.Collections.Concurrent;
using MComic.Application.Abstractions.Providers;
using MComic.Domain.ValueObjects;

namespace MComic.Services.Covers;

/// <summary>
/// Loads comic covers on demand through <see cref="IComicProviderRegistry"/> with a bounded in-memory cache.
/// </summary>
/// <param name="providerRegistry">The registry used to resolve storage providers.</param>
public sealed class ComicCoverService(
    IComicProviderRegistry providerRegistry) : IComicCoverService
{
    /// <summary>
    /// Maximum number of cover images retained in memory simultaneously.
    /// </summary>
    private const int MaxCachedCovers = 50;

    /// <summary>
    /// Maximum permitted cover image payload size in bytes (5 MiB).
    /// </summary>
    private const int MaxCoverSizeBytes = 5 * 1024 * 1024;

    /// <summary>
    /// In-memory cover cache keyed by provider and resource identifier.
    /// </summary>
    private readonly ConcurrentDictionary<string, byte[]> _cache = new(StringComparer.Ordinal);

    /// <summary>
    /// Tracks insertion order to evict oldest covers when <see cref="MaxCachedCovers"/> is exceeded.
    /// </summary>
    private readonly ConcurrentQueue<string> _evictionQueue = new();

    /// <inheritdoc />
    public async Task<byte[]?> GetCoverBytesAsync(
        string providerId,
        string? coverResourceId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(providerId) || string.IsNullOrWhiteSpace(coverResourceId))
        {
            return null;
        }

        var cacheKey = $"{providerId}:{coverResourceId}";
        if (_cache.TryGetValue(cacheKey, out var cached))
        {
            return cached;
        }

        try
        {
            var storageProvider = providerRegistry.GetStorageProvider(providerId);
            var reference = new ProviderContentReference(providerId, coverResourceId);

            await using var stream = await storageProvider.OpenReadAsync(reference, cancellationToken)
                .ConfigureAwait(false);
            using var memoryStream = new MemoryStream();
            var buffer = new byte[16384];
            var totalRead = 0;

            while (true)
            {
                var bytesRead = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
                if (bytesRead == 0)
                {
                    break;
                }

                totalRead += bytesRead;
                if (totalRead > MaxCoverSizeBytes)
                {
                    return null;
                }

                memoryStream.Write(buffer, 0, bytesRead);
            }

            if (totalRead == 0)
            {
                return null;
            }

            var bytes = memoryStream.ToArray();
            AddToCache(cacheKey, bytes);
            return bytes;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            // Cover loading is non-critical; fall back gracefully to the styled placeholder.
            return null;
        }
    }

    /// <summary>
    /// Adds a cover image to the bounded in-memory cache and evicts the oldest entry if the capacity is exceeded.
    /// </summary>
    /// <param name="key">The cache key.</param>
    /// <param name="bytes">The cover image payload.</param>
    private void AddToCache(string key, byte[] bytes)
    {
        if (_cache.TryAdd(key, bytes))
        {
            _evictionQueue.Enqueue(key);
            while (_cache.Count > MaxCachedCovers && _evictionQueue.TryDequeue(out var oldestKey))
            {
                _cache.TryRemove(oldestKey, out _);
            }
        }
    }
}
