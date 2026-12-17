using MComic.Application.Abstractions.Providers;
using MComic.Application.Exceptions;

namespace MComic.Application.Services;

/// <summary>
/// Default registry resolving registered <see cref="IComicProvider"/> and <see cref="IComicStorageProvider"/> instances by identifier.
/// </summary>
/// <param name="providers">The registered comic discovery providers.</param>
/// <param name="storageProviders">The registered comic storage providers.</param>
public sealed class ComicProviderRegistry(
    IEnumerable<IComicProvider> providers,
    IEnumerable<IComicStorageProvider> storageProviders) : IComicProviderRegistry
{
    /// <summary>
    /// Stores discovery providers indexed case-insensitively by <see cref="IComicProvider.ProviderId"/>.
    /// </summary>
    private readonly Dictionary<string, IComicProvider> _providers = BuildDictionary(
        providers,
        provider => provider.ProviderId,
        nameof(providers));

    /// <summary>
    /// Stores storage providers indexed case-insensitively by <see cref="IComicStorageProvider.ProviderId"/>.
    /// </summary>
    private readonly Dictionary<string, IComicStorageProvider> _storageProviders = BuildDictionary(
        storageProviders,
        provider => provider.ProviderId,
        nameof(storageProviders));

    /// <inheritdoc />
    public IReadOnlyList<IComicProvider> GetProviders() => _providers.Values.ToList().AsReadOnly();

    /// <inheritdoc />
    public IComicProvider GetProvider(string providerId)
    {
        if (TryGetProvider(providerId, out var provider) && provider is not null)
        {
            return provider;
        }

        throw new ProviderNotFoundException(providerId ?? string.Empty);
    }

    /// <inheritdoc />
    public bool TryGetProvider(string providerId, out IComicProvider? provider)
    {
        if (string.IsNullOrWhiteSpace(providerId))
        {
            provider = null;
            return false;
        }

        return _providers.TryGetValue(providerId.Trim(), out provider);
    }

    /// <inheritdoc />
    public IComicStorageProvider GetStorageProvider(string providerId)
    {
        if (TryGetStorageProvider(providerId, out var storageProvider) && storageProvider is not null)
        {
            return storageProvider;
        }

        throw new ProviderNotFoundException(providerId ?? string.Empty);
    }

    /// <inheritdoc />
    public bool TryGetStorageProvider(string providerId, out IComicStorageProvider? storageProvider)
    {
        if (string.IsNullOrWhiteSpace(providerId))
        {
            storageProvider = null;
            return false;
        }

        return _storageProviders.TryGetValue(providerId.Trim(), out storageProvider);
    }

    /// <summary>
    /// Builds a case-insensitive lookup dictionary for registered provider instances, rejecting blank or duplicate provider identifiers.
    /// </summary>
    /// <typeparam name="TProvider">The provider interface type.</typeparam>
    /// <param name="items">The registered provider instances.</param>
    /// <param name="idSelector">The delegate selecting the provider identifier.</param>
    /// <param name="parameterName">The parameter name for validation errors.</param>
    /// <returns>A dictionary keyed by normalized provider identifier.</returns>
    /// <exception cref="ValidationException">Thrown when <paramref name="items"/> is null or contains blank or duplicate provider identifiers.</exception>
    private static Dictionary<string, TProvider> BuildDictionary<TProvider>(
        IEnumerable<TProvider> items,
        Func<TProvider, string> idSelector,
        string parameterName)
    {
        if (items is null)
        {
            throw new ValidationException($"Provider collection '{parameterName}' cannot be null.");
        }

        var map = new Dictionary<string, TProvider>(StringComparer.OrdinalIgnoreCase);

        foreach (var item in items)
        {
            var id = idSelector(item);
            if (string.IsNullOrWhiteSpace(id))
            {
                throw new ValidationException("Registered providers must define a non-empty ProviderId.");
            }

            var trimmed = id.Trim();
            if (!map.TryAdd(trimmed, item))
            {
                throw new ValidationException($"Duplicate provider identifier '{trimmed}' registered.");
            }
        }

        return map;
    }
}
