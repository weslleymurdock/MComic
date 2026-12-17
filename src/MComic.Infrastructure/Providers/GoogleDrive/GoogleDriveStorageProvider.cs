using System.Buffers;
using MComic.Application.Abstractions.Providers;
using MComic.Application.Contracts;
using MComic.Application.Exceptions;
using MComic.Domain.ValueObjects;
using MComic.Infrastructure.Providers.GoogleDrive.Client;
using Microsoft.Extensions.Options;

namespace MComic.Infrastructure.Providers.GoogleDrive;

/// <summary>
/// Implements <see cref="IComicStorageProvider"/> for streaming and downloading publicly accessible Google Drive files.
/// </summary>
/// <param name="apiClient">The Google Drive API v3 client used to open streaming media responses.</param>
/// <param name="urlParser">The parser and validator for Google Drive public URLs and identifiers.</param>
/// <param name="options">The Google Drive provider configuration options.</param>
public sealed class GoogleDriveStorageProvider(
    IGoogleDriveApiClient apiClient,
    IGoogleDriveUrlParser urlParser,
    IOptions<GoogleDriveProviderOptions> options) : IComicStorageProvider
{
    /// <inheritdoc />
    public string ProviderId => GoogleDriveProviderConstants.ProviderId;

    /// <inheritdoc />
    public async Task<Stream> OpenReadAsync(
        ProviderContentReference resourceReference,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(resourceReference);
        cancellationToken.ThrowIfCancellationRequested();

        var parsed = urlParser.ParseReference(resourceReference);
        var content = await apiClient.OpenFileStreamAsync(
                parsed.ResourceId,
                parsed.ResourceKey,
                cancellationToken)
            .ConfigureAwait(false);

        return content.Stream;
    }

    /// <inheritdoc />
    public async Task DownloadAsync(
        ProviderContentReference resourceReference,
        Stream destination,
        IProgress<DownloadProgress>? progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(resourceReference);
        ArgumentNullException.ThrowIfNull(destination);
        cancellationToken.ThrowIfCancellationRequested();

        if (!destination.CanWrite)
        {
            throw new ValidationException("Destination stream must be writable.");
        }

        var config = options.Value;
        config.Validate();

        var parsed = urlParser.ParseReference(resourceReference);
        var content = await apiClient.OpenFileStreamAsync(
                parsed.ResourceId,
                parsed.ResourceKey,
                cancellationToken)
            .ConfigureAwait(false);

        await using var sourceStream = content.Stream;
        var buffer = ArrayPool<byte>.Shared.Rent(config.DownloadBufferSize);
        long totalRead = 0;

        try
        {
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var bytesRead = await sourceStream.ReadAsync(
                        buffer.AsMemory(0, config.DownloadBufferSize),
                        cancellationToken)
                    .ConfigureAwait(false);

                if (bytesRead == 0)
                {
                    break;
                }

                await destination.WriteAsync(
                        buffer.AsMemory(0, bytesRead),
                        cancellationToken)
                    .ConfigureAwait(false);

                totalRead += bytesRead;
                progress?.Report(new DownloadProgress(totalRead, content.ContentLength));
            }

            await destination.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is IOException or HttpRequestException)
        {
            throw new ProviderAccessException(
                ProviderId,
                $"An I/O error occurred while streaming Google Drive file '{parsed.ResourceId}'.",
                ex);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }
}
