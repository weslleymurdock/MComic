using System.Net;
using System.Text.Json;
using MComic.Application.Exceptions;
using MComic.Infrastructure.Providers.GoogleDrive.Models;
using MComic.Infrastructure.Providers.GoogleDrive.Resilience;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MComic.Infrastructure.Providers.GoogleDrive.Client;

/// <summary>
/// Implements Google Drive API v3 REST requests over <see cref="HttpClient"/> with pagination, streaming downloads,
/// structured error handling, and bounded retries.
/// </summary>
/// <param name="httpClientFactory">The HTTP client factory used to create configured Google Drive clients.</param>
/// <param name="options">The Google Drive provider options.</param>
/// <param name="retryPolicy">The retry policy handling transient HTTP and network failures.</param>
/// <param name="logger">The logger used for sanitized technical diagnostics.</param>
public sealed class GoogleDriveApiClient(
    IHttpClientFactory httpClientFactory,
    IOptions<GoogleDriveProviderOptions> options,
    IGoogleDriveRetryPolicy retryPolicy,
    ILogger<GoogleDriveApiClient> logger) : IGoogleDriveApiClient
{
    /// <summary>
    /// Defines the Google Drive API v3 fields requested for single-file metadata lookups.
    /// </summary>
    private const string FileFields =
        "id,name,mimeType,size,modifiedTime,parents,webViewLink,webContentLink,md5Checksum,description,trashed,capabilities(canDownload),shortcutDetails(targetId,targetMimeType),imageMediaMetadata(width,height)";

    /// <summary>
    /// Defines the Google Drive API v3 fields requested for paginated folder listings.
    /// </summary>
    private const string FileListFields = "nextPageToken,files(" + FileFields + ")";

    /// <summary>
    /// Defines JSON serialization options for deserializing Google Drive API v3 responses.
    /// </summary>
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Defines Google Drive API error reasons on HTTP 403 responses that represent transient rate limiting.
    /// </summary>
    private static readonly HashSet<string> TransientForbiddenReasons = new(StringComparer.OrdinalIgnoreCase)
    {
        "rateLimitExceeded",
        "userRateLimitExceeded",
        "sharingRateLimitExceeded",
        "backendError",
    };

    /// <inheritdoc />
    public async Task<GoogleDriveFileDto> GetFileMetadataAsync(
        string fileId,
        string? resourceKey,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var config = GetValidatedConfiguration();
        var client = CreateClient(config);

        var requestUri = BuildMetadataUri(config, fileId);
        using var response = await retryPolicy.ExecuteAsync(
                "GetFileMetadata",
                ct => SendRequestAsync(client, requestUri, fileId, resourceKey, HttpCompletionOption.ResponseContentRead, ct),
                EvaluateRetryDecisionAsync,
                cancellationToken)
            .ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            await ThrowForErrorResponseAsync(response, fileId, cancellationToken).ConfigureAwait(false);
        }

        GoogleDriveFileDto? file;
        try
        {
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            file = await JsonSerializer.DeserializeAsync<GoogleDriveFileDto>(stream, JsonOptions, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (JsonException ex)
        {
            logger.LogError(ex, "Failed to deserialize Google Drive metadata response for resource '{ResourceId}'.", fileId);
            throw new ProviderAccessException(
                GoogleDriveProviderConstants.ProviderId,
                $"Google Drive returned an invalid metadata payload for resource '{fileId}'.",
                ex);
        }

        if (file is null || string.IsNullOrWhiteSpace(file.Id))
        {
            throw new ProviderAccessException(
                GoogleDriveProviderConstants.ProviderId,
                $"Google Drive returned an empty metadata payload for resource '{fileId}'.");
        }

        if (file.Trashed == true)
        {
            throw new NotFoundException("GoogleDriveResource", fileId);
        }

        return file;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<GoogleDriveFileDto>> ListFolderChildrenAsync(
        string folderId,
        string? resourceKey,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var config = GetValidatedConfiguration();
        var client = CreateClient(config);

        var items = new List<GoogleDriveFileDto>();
        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        var seenPageTokens = new HashSet<string>(StringComparer.Ordinal);
        string? pageToken = null;

        do
        {
            cancellationToken.ThrowIfCancellationRequested();

            var requestUri = BuildListChildrenUri(config, folderId, pageToken);
            using var response = await retryPolicy.ExecuteAsync(
                    "ListFolderChildren",
                    ct => SendRequestAsync(client, requestUri, folderId, resourceKey, HttpCompletionOption.ResponseContentRead, ct),
                    EvaluateRetryDecisionAsync,
                    cancellationToken)
                .ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                await ThrowForErrorResponseAsync(response, folderId, cancellationToken).ConfigureAwait(false);
            }

            GoogleDriveFileListResponseDto? page;
            try
            {
                await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
                page = await JsonSerializer.DeserializeAsync<GoogleDriveFileListResponseDto>(stream, JsonOptions, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (JsonException ex)
            {
                logger.LogError(ex, "Failed to deserialize Google Drive folder listing for folder '{FolderId}'.", folderId);
                throw new ProviderAccessException(
                    GoogleDriveProviderConstants.ProviderId,
                    $"Google Drive returned an invalid folder listing payload for folder '{folderId}'.",
                    ex);
            }

            if (page?.Files is not null)
            {
                foreach (var entry in page.Files)
                {
                    if (entry is null || string.IsNullOrWhiteSpace(entry.Id) || entry.Trashed == true)
                    {
                        continue;
                    }

                    if (seenIds.Add(entry.Id))
                    {
                        items.Add(entry);
                    }
                }
            }

            var nextToken = string.IsNullOrWhiteSpace(page?.NextPageToken) ? null : page.NextPageToken.Trim();
            if (nextToken is not null && !seenPageTokens.Add(nextToken))
            {
                logger.LogWarning(
                    "Google Drive returned a repeated pagination token while listing folder '{FolderId}'. Stopping pagination to prevent an infinite loop.",
                    folderId);
                break;
            }

            pageToken = nextToken;
        }
        while (pageToken is not null);

        return items.AsReadOnly();
    }

    /// <inheritdoc />
    public async Task<GoogleDriveContentStream> OpenFileStreamAsync(
        string fileId,
        string? resourceKey,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var config = GetValidatedConfiguration();
        var client = CreateClient(config);

        var requestUri = BuildDownloadUri(config, fileId);
        var response = await retryPolicy.ExecuteAsync(
                "OpenFileStream",
                ct => SendRequestAsync(client, requestUri, fileId, resourceKey, HttpCompletionOption.ResponseHeadersRead, ct),
                EvaluateRetryDecisionAsync,
                cancellationToken)
            .ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            using (response)
            {
                await ThrowForErrorResponseAsync(response, fileId, cancellationToken).ConfigureAwait(false);
            }
        }

        try
        {
            var contentStream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            var wrappedStream = new HttpResponseStream(response, contentStream);
            var contentLength = response.Content.Headers.ContentLength;
            var contentType = response.Content.Headers.ContentType?.MediaType;

            return new GoogleDriveContentStream(wrappedStream, contentLength, contentType);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            response.Dispose();
            throw;
        }
        catch (Exception ex)
        {
            response.Dispose();
            throw new ProviderAccessException(
                GoogleDriveProviderConstants.ProviderId,
                $"Failed to open content stream for Google Drive file '{fileId}'.",
                ex);
        }
    }

    /// <summary>
    /// Validates provider options and ensures that a Google Drive API key is configured.
    /// </summary>
    /// <returns>The validated <see cref="GoogleDriveProviderOptions"/> instance.</returns>
    /// <exception cref="ProviderAccessException">Thrown when <see cref="GoogleDriveProviderOptions.ApiKey"/> is not configured.</exception>
    private GoogleDriveProviderOptions GetValidatedConfiguration()
    {
        var config = options.Value;
        config.Validate();

        if (string.IsNullOrWhiteSpace(config.ApiKey))
        {
            throw new ProviderAccessException(
                GoogleDriveProviderConstants.ProviderId,
                "Google Drive API key is not configured. Configure GoogleDriveProviderOptions.ApiKey to access public Google Drive resources.");
        }

        return config;
    }

    /// <summary>
    /// Creates and configures an <see cref="HttpClient"/> for Google Drive API v3 requests.
    /// </summary>
    /// <param name="config">The validated provider configuration.</param>
    /// <returns>A configured <see cref="HttpClient"/> instance.</returns>
    private HttpClient CreateClient(GoogleDriveProviderOptions config)
    {
        var client = httpClientFactory.CreateClient(GoogleDriveProviderConstants.HttpClientName);
        if (client.Timeout != config.RequestTimeout)
        {
            client.Timeout = config.RequestTimeout;
        }

        return client;
    }

    /// <summary>
    /// Sends a single HTTP GET request to Google Drive API v3, attaching any optional resource key header.
    /// </summary>
    /// <param name="client">The HTTP client used to send the request.</param>
    /// <param name="requestUri">The target Google Drive API v3 request URI.</param>
    /// <param name="resourceId">The Google Drive resource identifier for optional resource key header formatting.</param>
    /// <param name="resourceKey">The optional Google Drive resource key.</param>
    /// <param name="completionOption">The HTTP completion option controlling whether headers or content are buffered.</param>
    /// <param name="cancellationToken">The token used to cancel the request.</param>
    /// <returns>The raw <see cref="HttpResponseMessage"/>.</returns>
    private static async Task<HttpResponseMessage> SendRequestAsync(
        HttpClient client,
        Uri requestUri,
        string resourceId,
        string? resourceKey,
        HttpCompletionOption completionOption,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, requestUri);
        if (!string.IsNullOrWhiteSpace(resourceKey))
        {
            request.Headers.TryAddWithoutValidation("X-Goog-Drive-Resource-Keys", $"{resourceId}/{resourceKey}");
        }

        return await client.SendAsync(request, completionOption, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Builds the Google Drive API v3 metadata URI for a file or folder.
    /// </summary>
    /// <param name="config">The validated provider configuration.</param>
    /// <param name="fileId">The validated file or folder identifier.</param>
    /// <returns>The absolute metadata request URI.</returns>
    private static Uri BuildMetadataUri(GoogleDriveProviderOptions config, string fileId)
    {
        var baseUri = EnsureTrailingSlash(config.BaseUrl);
        var relative = $"files/{Uri.EscapeDataString(fileId)}?fields={Uri.EscapeDataString(FileFields)}&supportsAllDrives=true&key={Uri.EscapeDataString(config.ApiKey!)}";
        return new Uri(baseUri, relative);
    }

    /// <summary>
    /// Builds the Google Drive API v3 folder children listing URI.
    /// </summary>
    /// <param name="config">The validated provider configuration.</param>
    /// <param name="folderId">The validated folder identifier.</param>
    /// <param name="pageToken">The optional continuation token for pagination.</param>
    /// <returns>The absolute folder listing request URI.</returns>
    private static Uri BuildListChildrenUri(GoogleDriveProviderOptions config, string folderId, string? pageToken)
    {
        var baseUri = EnsureTrailingSlash(config.BaseUrl);
        var escapedQueryFolderId = folderId.Replace("'", "\\'", StringComparison.Ordinal);
        var query = $"'{escapedQueryFolderId}' in parents and trashed = false";

        var relative =
            $"files?q={Uri.EscapeDataString(query)}" +
            $"&fields={Uri.EscapeDataString(FileListFields)}" +
            $"&pageSize={config.PageSize}" +
            $"&orderBy={Uri.EscapeDataString("folder,name_natural")}" +
            "&includeItemsFromAllDrives=true" +
            "&supportsAllDrives=true" +
            $"&key={Uri.EscapeDataString(config.ApiKey!)}";

        if (!string.IsNullOrWhiteSpace(pageToken))
        {
            relative += $"&pageToken={Uri.EscapeDataString(pageToken)}";
        }

        return new Uri(baseUri, relative);
    }

    /// <summary>
    /// Builds the Google Drive API v3 media download URI for a file.
    /// </summary>
    /// <param name="config">The validated provider configuration.</param>
    /// <param name="fileId">The validated file identifier.</param>
    /// <returns>The absolute media download request URI.</returns>
    private static Uri BuildDownloadUri(GoogleDriveProviderOptions config, string fileId)
    {
        var baseUri = EnsureTrailingSlash(config.BaseUrl);
        var relative = $"files/{Uri.EscapeDataString(fileId)}?alt=media&supportsAllDrives=true&key={Uri.EscapeDataString(config.ApiKey!)}";
        return new Uri(baseUri, relative);
    }

    /// <summary>
    /// Ensures that the configured base URL ends with a trailing forward slash so relative API paths resolve cleanly.
    /// </summary>
    /// <param name="baseUrl">The configured base URL string.</param>
    /// <returns>An absolute <see cref="Uri"/> ending with <c>/</c>.</returns>
    private static Uri EnsureTrailingSlash(string baseUrl)
    {
        var trimmed = baseUrl.Trim();
        if (!trimmed.EndsWith('/'))
        {
            trimmed += "/";
        }

        return new Uri(trimmed, UriKind.Absolute);
    }

    /// <summary>
    /// Evaluates a non-success HTTP response to determine whether it represents a transient failure that should be retried.
    /// </summary>
    /// <param name="response">The non-success HTTP response.</param>
    /// <param name="cancellationToken">The token used to cancel reading error payloads.</param>
    /// <returns>A <see cref="GoogleDriveRetryDecision"/> describing retry eligibility and optional delay.</returns>
    private static async Task<GoogleDriveRetryDecision> EvaluateRetryDecisionAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        var retryAfter = ExtractRetryAfter(response);
        var statusCode = response.StatusCode;

        if (statusCode == HttpStatusCode.TooManyRequests)
        {
            return new GoogleDriveRetryDecision(true, retryAfter, "rate-limited-429");
        }

        if (statusCode is HttpStatusCode.RequestTimeout or
            HttpStatusCode.InternalServerError or
            HttpStatusCode.BadGateway or
            HttpStatusCode.ServiceUnavailable or
            HttpStatusCode.GatewayTimeout)
        {
            return new GoogleDriveRetryDecision(true, retryAfter, $"transient-http-{(int)statusCode}");
        }

        if (statusCode == HttpStatusCode.Forbidden)
        {
            var errorBody = await TryReadErrorPayloadAsync(response, cancellationToken).ConfigureAwait(false);
            var reason = errorBody?.Errors?.FirstOrDefault()?.Reason;
            if (!string.IsNullOrWhiteSpace(reason) && TransientForbiddenReasons.Contains(reason))
            {
                return new GoogleDriveRetryDecision(true, retryAfter, reason);
            }
        }

        return new GoogleDriveRetryDecision(false, Reason: $"permanent-http-{(int)statusCode}");
    }

    /// <summary>
    /// Translates a final non-success Google Drive HTTP response into the appropriate provider-independent Application exception.
    /// </summary>
    /// <param name="response">The failed HTTP response.</param>
    /// <param name="resourceId">The Google Drive resource identifier being accessed.</param>
    /// <param name="cancellationToken">The token used to cancel reading the error payload.</param>
    /// <returns>A task that always throws a domain/application exception.</returns>
    private async Task ThrowForErrorResponseAsync(
        HttpResponseMessage response,
        string resourceId,
        CancellationToken cancellationToken)
    {
        var errorBody = await TryReadErrorPayloadAsync(response, cancellationToken).ConfigureAwait(false);
        var reason = errorBody?.Errors?.FirstOrDefault()?.Reason;
        var apiMessage = SanitizeErrorMessage(errorBody?.Message, options.Value.ApiKey);
        var statusCode = response.StatusCode;

        logger.LogWarning(
            "Google Drive API returned HTTP {StatusCode} (reason: '{Reason}') for resource '{ResourceId}'.",
            (int)statusCode,
            reason ?? "unknown",
            resourceId);

        switch (statusCode)
        {
            case HttpStatusCode.NotFound:
                throw new NotFoundException("GoogleDriveResource", resourceId);

            case HttpStatusCode.BadRequest:
                throw new ValidationException(
                    $"Google Drive rejected the request for resource '{resourceId}' as invalid ({reason ?? "badRequest"}).");

            case HttpStatusCode.Unauthorized:
                throw new ProviderAccessException(
                    GoogleDriveProviderConstants.ProviderId,
                    "Google Drive rejected the request due to invalid or unauthorized API credentials.");

            case HttpStatusCode.Forbidden:
                if (!string.IsNullOrWhiteSpace(reason) && TransientForbiddenReasons.Contains(reason))
                {
                    throw new ProviderAccessException(
                        GoogleDriveProviderConstants.ProviderId,
                        $"Google Drive API rate limit exceeded for resource '{resourceId}' ({reason}).");
                }

                if (string.Equals(reason, "cannotDownloadFile", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(reason, "fileNotDownloadable", StringComparison.OrdinalIgnoreCase))
                {
                    throw new ProviderAccessException(
                        GoogleDriveProviderConstants.ProviderId,
                        $"Google Drive resource '{resourceId}' cannot be downloaded directly ({reason}).");
                }

                throw new ProviderAccessException(
                    GoogleDriveProviderConstants.ProviderId,
                    $"Access to Google Drive resource '{resourceId}' was denied. Ensure the resource is publicly shared ({reason ?? "forbidden"}).");

            case HttpStatusCode.TooManyRequests:
                throw new ProviderAccessException(
                    GoogleDriveProviderConstants.ProviderId,
                    $"Google Drive API rate limit exceeded for resource '{resourceId}'.");

            default:
                throw new ProviderAccessException(
                    GoogleDriveProviderConstants.ProviderId,
                    $"Google Drive API request for resource '{resourceId}' failed with HTTP {(int)statusCode}" +
                    (string.IsNullOrWhiteSpace(apiMessage) ? "." : $": {apiMessage}"));
        }
    }

    /// <summary>
    /// Attempts to deserialize a Google Drive JSON error payload without throwing if the response body is empty or non-JSON.
    /// </summary>
    /// <param name="response">The failed HTTP response.</param>
    /// <param name="cancellationToken">The token used to cancel reading the payload.</param>
    /// <returns>The parsed <see cref="GoogleDriveApiErrorBodyDto"/> if available; otherwise, <see langword="null"/>.</returns>
    private static async Task<GoogleDriveApiErrorBodyDto?> TryReadErrorPayloadAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        if (response.Content is null)
        {
            return null;
        }

        try
        {
            var raw = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(raw))
            {
                return null;
            }

            var envelope = JsonSerializer.Deserialize<GoogleDriveApiErrorResponseDto>(raw, JsonOptions);
            return envelope?.Error;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Extracts a server-suggested retry delay from the HTTP <c>Retry-After</c> header when present.
    /// </summary>
    /// <param name="response">The HTTP response message.</param>
    /// <returns>The parsed retry delay, or <see langword="null"/> if absent or invalid.</returns>
    private static TimeSpan? ExtractRetryAfter(HttpResponseMessage response)
    {
        var retryAfter = response.Headers.RetryAfter;
        if (retryAfter is null)
        {
            return null;
        }

        if (retryAfter.Delta is { } delta && delta >= TimeSpan.Zero)
        {
            return delta;
        }

        if (retryAfter.Date is { } date)
        {
            var remaining = date - DateTimeOffset.UtcNow;
            return remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero;
        }

        return null;
    }

    /// <summary>
    /// Sanitizes an API error message so sensitive query parameters and configured API keys cannot leak into logs or exceptions.
    /// </summary>
    /// <param name="message">The raw message returned by the API.</param>
    /// <param name="apiKey">The configured API key to redact if echoed verbatim.</param>
    /// <returns>A sanitized message string.</returns>
    private static string? SanitizeErrorMessage(string? message, string? apiKey)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return null;
        }

        var sanitized = message.Trim();
        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            sanitized = sanitized.Replace(apiKey.Trim(), "[REDACTED]", StringComparison.Ordinal);
        }

        var keyIndex = sanitized.IndexOf("key=", StringComparison.OrdinalIgnoreCase);
        return keyIndex >= 0 ? sanitized[..keyIndex] + "key=[REDACTED]" : sanitized;
    }

    /// <summary>
    /// Wraps an HTTP content stream so disposing the stream also disposes the owning <see cref="HttpResponseMessage"/>.
    /// </summary>
    /// <param name="response">The owning HTTP response message.</param>
    /// <param name="innerStream">The underlying readable HTTP content stream.</param>
    private sealed class HttpResponseStream(
        HttpResponseMessage response,
        Stream innerStream) : Stream
    {
        /// <summary>
        /// Tracks whether this stream wrapper has already been disposed.
        /// </summary>
        private bool _disposed;

        /// <inheritdoc />
        public override bool CanRead => innerStream.CanRead;

        /// <inheritdoc />
        public override bool CanSeek => innerStream.CanSeek;

        /// <inheritdoc />
        public override bool CanWrite => false;

        /// <inheritdoc />
        public override long Length => innerStream.Length;

        /// <inheritdoc />
        public override long Position
        {
            get => innerStream.Position;
            set => innerStream.Position = value;
        }

        /// <inheritdoc />
        public override void Flush() => innerStream.Flush();

        /// <inheritdoc />
        public override int Read(byte[] buffer, int offset, int count)
        {
            return innerStream.Read(buffer, offset, count);
        }

        /// <inheritdoc />
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            return innerStream.ReadAsync(buffer, cancellationToken);
        }

        /// <inheritdoc />
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            return innerStream.ReadAsync(buffer, offset, count, cancellationToken);
        }

        /// <inheritdoc />
        public override long Seek(long offset, SeekOrigin origin) => innerStream.Seek(offset, origin);

        /// <inheritdoc />
        public override void SetLength(long value) => throw new NotSupportedException();

        /// <inheritdoc />
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        /// <inheritdoc />
        protected override void Dispose(bool disposing)
        {
            if (!_disposed && disposing)
            {
                _disposed = true;
                innerStream.Dispose();
                response.Dispose();
            }

            base.Dispose(disposing);
        }

        /// <inheritdoc />
        public override async ValueTask DisposeAsync()
        {
            if (!_disposed)
            {
                _disposed = true;
                await innerStream.DisposeAsync().ConfigureAwait(false);
                response.Dispose();
            }

            await base.DisposeAsync().ConfigureAwait(false);
        }
    }
}
