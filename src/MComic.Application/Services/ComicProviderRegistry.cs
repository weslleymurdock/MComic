using System.Text.RegularExpressions;
using MComic.Application.Abstractions.Providers;
using MComic.Application.Exceptions;

namespace MComic.Application.Services;

/// <summary>
/// Default registry resolving registered <see cref="IComicProvider"/>, <see cref="IComicStorageProvider"/>,
/// and <see cref="IComicProviderMetadataProvider"/> instances by validated provider identifier.
/// </summary>
/// <param name="providers">The registered comic discovery providers.</param>
/// <param name="storageProviders">The registered comic storage providers.</param>
/// <param name="metadataProviders">Optional registered provider metadata and capability providers.</param>
public sealed partial class ComicProviderRegistry(
    IEnumerable<IComicProvider> providers,
    IEnumerable<IComicStorageProvider> storageProviders,
    IEnumerable<IComicProviderMetadataProvider>? metadataProviders = null) : IComicProviderRegistry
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

    /// <summary>
    /// Stores optional provider metadata providers indexed case-insensitively by <see cref="IComicProviderMetadataProvider.ProviderId"/>.
    /// </summary>
    private readonly Dictionary<string, IComicProviderMetadataProvider> _metadataProviders = BuildDictionary(
        metadataProviders ?? [],
        provider => provider.ProviderId,
        nameof(metadataProviders));

    /// <inheritdoc />
    public IReadOnlyList<IComicProvider> GetProviders() =>
        _providers.Values
            .OrderBy(provider => provider.ProviderId, StringComparer.OrdinalIgnoreCase)
            .ToList()
            .AsReadOnly();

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

    /// <inheritdoc />
    public IReadOnlyList<IComicStorageProvider> GetStorageProviders() =>
        _storageProviders.Values
            .OrderBy(provider => provider.ProviderId, StringComparer.OrdinalIgnoreCase)
            .ToList()
            .AsReadOnly();

    /// <inheritdoc />
    public bool TryGetMetadataProvider(string providerId, out IComicProviderMetadataProvider? metadataProvider)
    {
        if (string.IsNullOrWhiteSpace(providerId))
        {
            metadataProvider = null;
            return false;
        }

        return _metadataProviders.TryGetValue(providerId.Trim(), out metadataProvider);
    }

    /// <summary>
    /// Validates whether a provider identifier conforms to the allowed safe identifier format.
    /// </summary>
    /// <param name="providerId">The provider identifier to validate.</param>
    /// <returns><see langword="true"/> if valid; otherwise, <see langword="false"/>.</returns>
    public static bool IsValidProviderId(string? providerId)
    {
        return !string.IsNullOrWhiteSpace(providerId) &&
               ProviderIdRegex().IsMatch(providerId.Trim());
    }

    /// <summary>
    /// Builds a case-insensitive lookup dictionary for registered provider instances, rejecting null,
    /// blank, malformed, or duplicate provider identifiers.
    /// </summary>
    /// <typeparam name="TProvider">The provider interface type.</typeparam>
    /// <param name="items">The registered provider instances.</param>
    /// <param name="idSelector">The delegate selecting the provider identifier.</param>
    /// <param name="parameterName">The parameter name for validation errors.</param>
    /// <returns>A dictionary keyed by normalized provider identifier.</returns>
    /// <exception cref="ValidationException">
    /// Thrown when <paramref name="items"/> is null or contains null items, blank/invalid identifiers, or duplicate identifiers.
    /// </exception>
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
            if (item is null)
            {
                throw new ValidationException($"Provider collection '{parameterName}' cannot contain null entries.");
            }

            var id = idSelector(item);
            if (string.IsNullOrWhiteSpace(id))
            {
                throw new ValidationException("Registered providers must define a non-empty ProviderId.");
            }

            var trimmed = id.Trim();
            if (!IsValidProviderId(trimmed))
            {
                throw new ValidationException(
                    $"Provider identifier '{trimmed}' is invalid. Identifiers must start with an alphanumeric character and contain only ASCII letters, digits, hyphens, or underscores (max 64 characters).");
            }

            if (!map.TryAdd(trimmed, item))
            {
                throw new ValidationException($"Duplicate provider identifier '{trimmed}' registered.");
            }
        }

        return map;
    }

    /// <summary>
    /// Matches valid provider identifiers (<c>[A-Za-z0-9][A-Za-z0-9_-]{0,63}</c>).
    /// </summary>
    /// <returns>The compiled regular expression.</returns>
    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9_-]{0,63}$", RegexOptions.CultureInvariant)]
    private static partial Regex ProviderIdRegex();
}
