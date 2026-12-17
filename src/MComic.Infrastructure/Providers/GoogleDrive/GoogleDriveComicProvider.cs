using MComic.Application.Abstractions.Common;
using MComic.Application.Abstractions.Providers;
using MComic.Application.Exceptions;
using MComic.Domain.Entities;
using MComic.Domain.Enums;
using MComic.Domain.ValueObjects;
using MComic.Infrastructure.Providers.GoogleDrive.Classification;
using MComic.Infrastructure.Providers.GoogleDrive.Client;
using MComic.Infrastructure.Providers.GoogleDrive.Mapping;
using MComic.Infrastructure.Providers.GoogleDrive.Models;
using Microsoft.Extensions.Options;

namespace MComic.Infrastructure.Providers.GoogleDrive;

/// <summary>
/// Implements <see cref="IComicProvider"/> for publicly accessible Google Drive folders and comic files via Google Drive API v3.
/// </summary>
/// <param name="apiClient">The Google Drive API v3 client.</param>
/// <param name="urlParser">The parser and validator for Google Drive public URLs and identifiers.</param>
/// <param name="classifier">The classifier identifying folders, supported comic formats, images, and covers.</param>
/// <param name="mapper">The mapper converting Google Drive DTOs into provider-independent Domain models.</param>
/// <param name="dateTimeProvider">The clock used for fallback timestamps when Google Drive omits modification times.</param>
/// <param name="options">The Google Drive provider configuration options.</param>
public sealed class GoogleDriveComicProvider(
    IGoogleDriveApiClient apiClient,
    IGoogleDriveUrlParser urlParser,
    IGoogleDriveContentClassifier classifier,
    IGoogleDriveModelMapper mapper,
    IDateTimeProvider dateTimeProvider,
    IOptions<GoogleDriveProviderOptions> options) : IComicProvider
{
    /// <inheritdoc />
    public string ProviderId => GoogleDriveProviderConstants.ProviderId;

    /// <inheritdoc />
    public string DisplayName => GoogleDriveProviderConstants.DisplayName;

    /// <inheritdoc />
    public async Task<IReadOnlyList<ComicCollection>> DiscoverCollectionsAsync(
        ProviderContentReference? rootReference,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var config = options.Value;
        config.Validate();

        GoogleDriveParsedResource parsedRoot;
        if (rootReference is not null)
        {
            parsedRoot = urlParser.ParseReference(rootReference);
        }
        else if (!string.IsNullOrWhiteSpace(config.DefaultRootFolderId))
        {
            parsedRoot = urlParser.Parse(config.DefaultRootFolderId);
        }
        else
        {
            return Array.Empty<ComicCollection>();
        }

        var rootMetadata = await apiClient.GetFileMetadataAsync(
                parsedRoot.ResourceId,
                parsedRoot.ResourceKey,
                cancellationToken)
            .ConfigureAwait(false);

        if (classifier.IsShortcut(rootMetadata))
        {
            throw new ProviderAccessException(
                ProviderId,
                $"Google Drive resource '{parsedRoot.ResourceId}' is a shortcut, which is not supported for public collection discovery.");
        }

        if (!classifier.IsFolder(rootMetadata))
        {
            throw new ValidationException(
                $"Google Drive resource '{parsedRoot.ResourceId}' is not a folder and cannot be enumerated as a collection.");
        }

        var children = await apiClient.ListFolderChildrenAsync(
                rootMetadata.Id!,
                parsedRoot.ResourceKey,
                cancellationToken)
            .ConfigureAwait(false);

        var collections = new List<ComicCollection>();
        var seenCollectionIds = new HashSet<string>(StringComparer.Ordinal);

        var subfolders = children
            .Where(child => classifier.IsFolder(child) && !string.IsNullOrWhiteSpace(child.Id))
            .OrderBy(child => child.Name, Comparer<string?>.Create(mapper.CompareNaturalNames))
            .ThenBy(child => child.Id, StringComparer.Ordinal)
            .ToList();

        var hasDirectComicsOrImages = children.Any(child =>
            classifier.ResolveComicFileFormat(child) != ComicFormat.Unknown ||
            classifier.IsSupportedImage(child));

        if (hasDirectComicsOrImages || subfolders.Count == 0)
        {
            if (seenCollectionIds.Add(rootMetadata.Id!))
            {
                collections.Add(mapper.MapToCollection(rootMetadata));
            }
        }

        foreach (var subfolder in subfolders)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (seenCollectionIds.Add(subfolder.Id!))
            {
                collections.Add(mapper.MapToCollection(subfolder));
            }
        }

        return collections.AsReadOnly();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ComicBook>> DiscoverComicsAsync(
        ProviderContentReference collectionReference,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(collectionReference);
        cancellationToken.ThrowIfCancellationRequested();

        var config = options.Value;
        config.Validate();

        var parsed = urlParser.ParseReference(collectionReference);
        var rootItem = await apiClient.GetFileMetadataAsync(
                parsed.ResourceId,
                parsed.ResourceKey,
                cancellationToken)
            .ConfigureAwait(false);

        if (classifier.IsShortcut(rootItem))
        {
            throw new ProviderAccessException(
                ProviderId,
                $"Google Drive resource '{parsed.ResourceId}' is a shortcut, which is not supported.");
        }

        var now = dateTimeProvider.UtcNow;

        if (!classifier.IsFolder(rootItem))
        {
            var format = classifier.ResolveComicFileFormat(rootItem);
            if (format == ComicFormat.Unknown)
            {
                throw new UnsupportedComicFormatException(
                    ComicFormat.Unknown,
                    $"Google Drive file '{rootItem.Name ?? parsed.ResourceId}' is not a supported comic format.");
            }

            var comic = mapper.MapFileToComicBook(rootItem, format, coverImage: null, now);
            return [comic];
        }

        var discoveredComics = new List<ComicBook>();
        var visitedFolders = new HashSet<string>(StringComparer.Ordinal);
        var seenComicIds = new HashSet<string>(StringComparer.Ordinal);

        await DiscoverFolderRecursiveAsync(
                rootItem,
                parsed.ResourceKey,
                currentDepth: 1,
                maxDepth: config.MaxDiscoveryDepth,
                fallbackTimestamp: now,
                visitedFolders,
                seenComicIds,
                discoveredComics,
                cancellationToken)
            .ConfigureAwait(false);

        return discoveredComics.AsReadOnly();
    }

    /// <inheritdoc />
    public async Task<ComicMetadata> GetMetadataAsync(
        ProviderContentReference comicReference,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(comicReference);
        cancellationToken.ThrowIfCancellationRequested();

        var parsed = urlParser.ParseReference(comicReference);
        var item = await apiClient.GetFileMetadataAsync(
                parsed.ResourceId,
                parsed.ResourceKey,
                cancellationToken)
            .ConfigureAwait(false);

        if (classifier.IsShortcut(item))
        {
            throw new ProviderAccessException(
                ProviderId,
                $"Google Drive resource '{parsed.ResourceId}' is a shortcut, which is not supported.");
        }

        if (!classifier.IsFolder(item) &&
            classifier.ResolveComicFileFormat(item) == ComicFormat.Unknown &&
            !classifier.IsSupportedImage(item))
        {
            throw new UnsupportedComicFormatException(
                ComicFormat.Unknown,
                $"Google Drive file '{item.Name ?? parsed.ResourceId}' is not a supported comic format.");
        }

        return mapper.MapToComicMetadata(item);
    }

    /// <summary>
    /// Recursively discovers comic files and image-folder comics within a Google Drive folder up to <paramref name="maxDepth"/>.
    /// </summary>
    /// <param name="folder">The current Google Drive folder DTO.</param>
    /// <param name="resourceKey">The optional resource key associated with the root request.</param>
    /// <param name="currentDepth">The current one-based recursion depth.</param>
    /// <param name="maxDepth">The maximum allowed recursion depth.</param>
    /// <param name="fallbackTimestamp">The fallback timestamp for items without modification timestamps.</param>
    /// <param name="visitedFolders">The set of already-visited folder identifiers preventing duplicates and cycles.</param>
    /// <param name="seenComicIds">The set of already-emitted comic resource identifiers preventing duplicates.</param>
    /// <param name="discoveredComics">The accumulator list receiving discovered comic books in deterministic order.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A task that completes when the folder and its eligible descendants have been processed.</returns>
    private async Task DiscoverFolderRecursiveAsync(
        GoogleDriveFileDto folder,
        string? resourceKey,
        int currentDepth,
        int maxDepth,
        DateTimeOffset fallbackTimestamp,
        HashSet<string> visitedFolders,
        HashSet<string> seenComicIds,
        List<ComicBook> discoveredComics,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (string.IsNullOrWhiteSpace(folder.Id) || !visitedFolders.Add(folder.Id))
        {
            return;
        }

        var children = await apiClient.ListFolderChildrenAsync(
                folder.Id,
                resourceKey,
                cancellationToken)
            .ConfigureAwait(false);

        var orderedChildren = children
            .OrderBy(item => item.Name, Comparer<string?>.Create(mapper.CompareNaturalNames))
            .ThenBy(item => item.Id, StringComparer.Ordinal)
            .ToList();

        var comicFiles = new List<(GoogleDriveFileDto File, ComicFormat Format)>();
        var images = new List<GoogleDriveFileDto>();
        var subfolders = new List<GoogleDriveFileDto>();

        foreach (var child in orderedChildren)
        {
            if (classifier.IsShortcut(child) || classifier.IsGoogleWorkspaceNativeFile(child))
            {
                continue;
            }

            if (classifier.IsFolder(child))
            {
                subfolders.Add(child);
                continue;
            }

            var format = classifier.ResolveComicFileFormat(child);
            if (format != ComicFormat.Unknown)
            {
                comicFiles.Add((child, format));
                continue;
            }

            if (classifier.IsSupportedImage(child))
            {
                images.Add(child);
            }
        }

        var isSingleComicInFolder = comicFiles.Count == 1;
        foreach (var (comicFile, format) in comicFiles)
        {
            if (string.IsNullOrWhiteSpace(comicFile.Id) || !seenComicIds.Add(comicFile.Id))
            {
                continue;
            }

            var cover = classifier.FindMatchingCoverForComic(comicFile, images, isSingleComicInFolder);
            discoveredComics.Add(mapper.MapFileToComicBook(comicFile, format, cover, fallbackTimestamp));
        }

        // Treat a folder with standalone images (and no comic archive/PDF files) as an ImageFolder comic.
        if (comicFiles.Count == 0 && images.Count > 0 && seenComicIds.Add(folder.Id))
        {
            var explicitCover = images.FirstOrDefault(classifier.IsPotentialCoverImage);
            var pageImages = explicitCover is not null && images.Count > 1
                ? images.Where(img => !string.Equals(img.Id, explicitCover.Id, StringComparison.Ordinal)).ToList()
                : images;

            discoveredComics.Add(mapper.MapImageFolderToComicBook(
                folder,
                pageImages,
                explicitCover ?? pageImages[0],
                fallbackTimestamp));
        }

        if (currentDepth >= maxDepth)
        {
            return;
        }

        foreach (var subfolder in subfolders)
        {
            await DiscoverFolderRecursiveAsync(
                    subfolder,
                    resourceKey: null,
                    currentDepth + 1,
                    maxDepth,
                    fallbackTimestamp,
                    visitedFolders,
                    seenComicIds,
                    discoveredComics,
                    cancellationToken)
                .ConfigureAwait(false);
        }
    }
}
