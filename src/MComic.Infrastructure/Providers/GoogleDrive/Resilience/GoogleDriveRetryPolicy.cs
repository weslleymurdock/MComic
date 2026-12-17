using MComic.Application.Exceptions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MComic.Infrastructure.Providers.GoogleDrive.Resilience;

/// <summary>
/// Implements bounded exponential backoff with jitter for transient Google Drive API v3 HTTP and network errors.
/// </summary>
/// <param name="options">The Google Drive provider options containing retry bounds and delays.</param>
/// <param name="delayProvider">The delay provider used to wait between retry attempts.</param>
/// <param name="jitterProvider">The jitter provider used to randomize retry delays.</param>
/// <param name="logger">The logger used for technical retry diagnostics.</param>
public sealed class GoogleDriveRetryPolicy(
    IOptions<GoogleDriveProviderOptions> options,
    IGoogleDriveDelayProvider delayProvider,
    IGoogleDriveJitterProvider jitterProvider,
    ILogger<GoogleDriveRetryPolicy> logger) : IGoogleDriveRetryPolicy
{
    /// <inheritdoc />
    public async Task<HttpResponseMessage> ExecuteAsync(
        string operationName,
        Func<CancellationToken, Task<HttpResponseMessage>> requestFactory,
        Func<HttpResponseMessage, CancellationToken, Task<GoogleDriveRetryDecision>> shouldRetryResponse,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(requestFactory);
        ArgumentNullException.ThrowIfNull(shouldRetryResponse);

        var config = options.Value;
        config.Validate();

        var maxRetries = config.MaxRetryAttempts;

        for (var attempt = 0; ; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            HttpResponseMessage response;
            try
            {
                response = await requestFactory(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex) when (IsTransientException(ex, cancellationToken))
            {
                if (attempt >= maxRetries)
                {
                    logger.LogError(
                        ex,
                        "Google Drive operation '{OperationName}' failed after {AttemptCount} attempt(s) due to a transient error.",
                        operationName,
                        attempt + 1);

                    throw new ProviderAccessException(
                        GoogleDriveProviderConstants.ProviderId,
                        $"Google Drive operation '{operationName}' failed after {attempt + 1} attempt(s) due to a network or timeout error.",
                        ex);
                }

                var delay = ComputeDelay(attempt, serverRetryAfter: null, config);
                logger.LogWarning(
                    ex,
                    "Google Drive operation '{OperationName}' encountered a transient exception on attempt {Attempt}. Retrying in {DelayMs} ms.",
                    operationName,
                    attempt + 1,
                    (int)delay.TotalMilliseconds);

                await delayProvider.DelayAsync(delay, cancellationToken).ConfigureAwait(false);
                continue;
            }

            if (response.IsSuccessStatusCode)
            {
                return response;
            }

            var decision = await shouldRetryResponse(response, cancellationToken).ConfigureAwait(false);
            if (!decision.ShouldRetry || attempt >= maxRetries)
            {
                return response;
            }

            var retryDelay = ComputeDelay(attempt, decision.RetryAfter, config);
            logger.LogWarning(
                "Google Drive operation '{OperationName}' returned HTTP {StatusCode} ({Reason}) on attempt {Attempt}. Retrying in {DelayMs} ms.",
                operationName,
                (int)response.StatusCode,
                decision.Reason ?? "transient-error",
                attempt + 1,
                (int)retryDelay.TotalMilliseconds);

            response.Dispose();
            await delayProvider.DelayAsync(retryDelay, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Determines whether an exception thrown during an HTTP request represents a transient network or timeout failure.
    /// </summary>
    /// <param name="exception">The exception thrown during request execution.</param>
    /// <param name="cancellationToken">The caller's cancellation token.</param>
    /// <returns><see langword="true"/> if the exception is transient and eligible for retry; otherwise, <see langword="false"/>.</returns>
    private static bool IsTransientException(Exception exception, CancellationToken cancellationToken)
    {
        if (exception is OperationCanceledException)
        {
            // Only retry when HttpClient timed out internally rather than caller cancellation.
            return !cancellationToken.IsCancellationRequested;
        }

        return exception is HttpRequestException or IOException;
    }

    /// <summary>
    /// Computes the bounded backoff delay with jitter for a retry attempt, honoring server-provided <c>Retry-After</c> hints when present.
    /// </summary>
    /// <param name="attempt">The zero-based retry attempt index.</param>
    /// <param name="serverRetryAfter">An optional server-suggested retry delay.</param>
    /// <param name="config">The provider retry configuration.</param>
    /// <returns>A non-negative delay capped by <see cref="GoogleDriveProviderOptions.MaxRetryDelay"/>.</returns>
    private TimeSpan ComputeDelay(
        int attempt,
        TimeSpan? serverRetryAfter,
        GoogleDriveProviderOptions config)
    {
        if (serverRetryAfter is { } hint && hint >= TimeSpan.Zero)
        {
            return hint <= config.MaxRetryDelay ? hint : config.MaxRetryDelay;
        }

        var baseMilliseconds = config.InitialRetryDelay.TotalMilliseconds * Math.Pow(2, attempt);
        var jitterFactor = Math.Clamp(jitterProvider.NextJitterFactor(), 0.0, 0.999999);
        var jitteredMilliseconds = baseMilliseconds * (0.75 + (jitterFactor * 0.5));
        var boundedMilliseconds = Math.Min(jitteredMilliseconds, config.MaxRetryDelay.TotalMilliseconds);

        return TimeSpan.FromMilliseconds(Math.Max(0, boundedMilliseconds));
    }
}
