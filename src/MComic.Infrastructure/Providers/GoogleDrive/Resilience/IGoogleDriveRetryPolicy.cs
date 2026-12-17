namespace MComic.Infrastructure.Providers.GoogleDrive.Resilience;

/// <summary>
/// Evaluates retry eligibility and computes bounded backoff delays with jitter for Google Drive API requests.
/// </summary>
public interface IGoogleDriveRetryPolicy
{
    /// <summary>
    /// Executes an HTTP request operation with bounded retries for transient Google Drive and network failures.
    /// </summary>
    /// <param name="operationName">A descriptive operation name used in technical logs.</param>
    /// <param name="requestFactory">The delegate creating and sending an HTTP request for each attempt.</param>
    /// <param name="shouldRetryResponse">
    /// An asynchronous delegate inspecting a non-success HTTP response to determine whether it represents a transient failure
    /// and extracting any server-suggested retry delay.
    /// </param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>The final <see cref="HttpResponseMessage"/> returned by the operation.</returns>
    Task<HttpResponseMessage> ExecuteAsync(
        string operationName,
        Func<CancellationToken, Task<HttpResponseMessage>> requestFactory,
        Func<HttpResponseMessage, CancellationToken, Task<GoogleDriveRetryDecision>> shouldRetryResponse,
        CancellationToken cancellationToken);
}

/// <summary>
/// Represents the outcome of evaluating whether a Google Drive HTTP response should be retried.
/// </summary>
/// <param name="ShouldRetry"><see langword="true"/> if the failure is transient and eligible for retry; otherwise, <see langword="false"/>.</param>
/// <param name="RetryAfter">An optional server-suggested delay extracted from response headers.</param>
/// <param name="Reason">A concise technical reason describing why the response is or is not retried.</param>
public sealed record GoogleDriveRetryDecision(
    bool ShouldRetry,
    TimeSpan? RetryAfter = null,
    string? Reason = null);
