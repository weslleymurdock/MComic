using System.Net;
using System.Net.Http.Headers;
using MComic.Application.Abstractions.Providers;
using MComic.Application.Exceptions;
using MComic.Domain.ValueObjects;
using MComic.Infrastructure.Providers.GoogleDrive;
using MComic.Infrastructure.Tests.TestHelpers;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace MComic.Infrastructure.Tests.Providers.GoogleDrive;

/// <summary>
/// Tests for Google Drive API resilience: rate limiting, transient server errors, retry exhaustion, permanent errors,
/// cancellation during retry delays, and API key redaction.
/// </summary>
public sealed class GoogleDriveResilienceTests
{
    /// <summary>
    /// Verifies that HTTP 429 rate-limit responses with <c>Retry-After</c> are retried and succeed once the limit clears.
    /// </summary>
    [Fact]
    public async Task GetMetadataAsync_RateLimited429WithRetryAfter_RetriesAndSucceeds()
    {
        var delayProvider = new RecordingDelayProvider();
        var handler = new StubHttpMessageHandler((_, attempt, _) =>
        {
            if (attempt <= 2)
            {
                var rateLimited = StubHttpMessageHandler.DriveErrorResponse(
                    HttpStatusCode.TooManyRequests,
                    "rateLimitExceeded",
                    "Rate limit exceeded.");
                rateLimited.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(2));
                return Task.FromResult(rateLimited);
            }

            return Task.FromResult(StubHttpMessageHandler.JsonResponse(HttpStatusCode.OK, """
            {
              "id": "rate_limit_comic",
              "name": "Issue 01.cbz",
              "mimeType": "application/vnd.comicbook+zip",
              "description": "Recovered after rate limit."
            }
            """));
        });

        using var serviceProvider = GoogleDriveTestHarness.BuildServiceProvider(
            handler,
            delayProvider: delayProvider);
        var driveProvider = serviceProvider.GetRequiredService<IComicProviderRegistry>()
            .GetProvider(GoogleDriveProviderConstants.ProviderId);

        var metadata = await driveProvider.GetMetadataAsync(
            new ProviderContentReference(GoogleDriveProviderConstants.ProviderId, "rate_limit_comic"),
            TestContext.Current.CancellationToken);

        Assert.Equal("Recovered after rate limit.", metadata.Summary);
        Assert.Equal(3, handler.CallCount);
        Assert.Equal(2, delayProvider.Delays.Count);
        Assert.All(delayProvider.Delays, delay => Assert.Equal(TimeSpan.FromSeconds(2), delay));
    }

    /// <summary>
    /// Verifies that HTTP 403 responses with Google Drive's <c>userRateLimitExceeded</c> reason are treated as transient and retried.
    /// </summary>
    [Fact]
    public async Task GetMetadataAsync_ForbiddenRateLimit403_RetriesAndSucceeds()
    {
        var delayProvider = new RecordingDelayProvider();
        var handler = new StubHttpMessageHandler((_, attempt, _) =>
        {
            if (attempt == 1)
            {
                return Task.FromResult(StubHttpMessageHandler.DriveErrorResponse(
                    HttpStatusCode.Forbidden,
                    "userRateLimitExceeded",
                    "User rate limit exceeded."));
            }

            return Task.FromResult(StubHttpMessageHandler.JsonResponse(HttpStatusCode.OK, """
            {
              "id": "quota_comic",
              "name": "Issue 02.cbz",
              "mimeType": "application/vnd.comicbook+zip",
              "description": "Recovered after 403 quota."
            }
            """));
        });

        using var serviceProvider = GoogleDriveTestHarness.BuildServiceProvider(
            handler,
            delayProvider: delayProvider);
        var driveProvider = serviceProvider.GetRequiredService<IComicProviderRegistry>()
            .GetProvider(GoogleDriveProviderConstants.ProviderId);

        var metadata = await driveProvider.GetMetadataAsync(
            new ProviderContentReference(GoogleDriveProviderConstants.ProviderId, "quota_comic"),
            TestContext.Current.CancellationToken);

        Assert.Equal("Recovered after 403 quota.", metadata.Summary);
        Assert.Equal(2, handler.CallCount);
        Assert.Single(delayProvider.Delays);
    }

    /// <summary>
    /// Verifies that transient 5xx server failures retry with bounded backoff and throw <see cref="ProviderAccessException"/> on exhaustion.
    /// </summary>
    [Fact]
    public async Task GetMetadataAsync_TransientServerFailureExhaustion_RetriesUpToLimitAndThrows()
    {
        var delayProvider = new RecordingDelayProvider();
        var handler = new StubHttpMessageHandler((_, _, _) =>
            Task.FromResult(StubHttpMessageHandler.DriveErrorResponse(
                HttpStatusCode.ServiceUnavailable,
                "backendError",
                "Backend error.")));

        using var serviceProvider = GoogleDriveTestHarness.BuildServiceProvider(
            handler,
            configureOptions: options => options.MaxRetryAttempts = 2,
            delayProvider: delayProvider);
        var driveProvider = serviceProvider.GetRequiredService<IComicProviderRegistry>()
            .GetProvider(GoogleDriveProviderConstants.ProviderId);

        var exception = await Assert.ThrowsAsync<ProviderAccessException>(() =>
            driveProvider.GetMetadataAsync(
                new ProviderContentReference(GoogleDriveProviderConstants.ProviderId, "unstable_comic"),
                TestContext.Current.CancellationToken));

        Assert.Equal(3, handler.CallCount);
        Assert.Equal(2, delayProvider.Delays.Count);
        Assert.DoesNotContain(GoogleDriveTestHarness.TestApiKey, exception.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// Verifies that permanent API failures (400, 401, 403 forbidden, 404) are never retried.
    /// </summary>
    /// <param name="statusCode">The permanent HTTP status code.</param>
    /// <param name="reason">The Google Drive error reason.</param>
    [Theory]
    [InlineData(HttpStatusCode.BadRequest, "invalid")]
    [InlineData(HttpStatusCode.Unauthorized, "authError")]
    [InlineData(HttpStatusCode.Forbidden, "forbidden")]
    [InlineData(HttpStatusCode.NotFound, "notFound")]
    public async Task GetMetadataAsync_PermanentApiFailure_DoesNotRetry(HttpStatusCode statusCode, string reason)
    {
        var delayProvider = new RecordingDelayProvider();
        var handler = new StubHttpMessageHandler((_, _, _) =>
            Task.FromResult(StubHttpMessageHandler.DriveErrorResponse(
                statusCode,
                reason,
                $"Failure with key={GoogleDriveTestHarness.TestApiKey}")));

        using var serviceProvider = GoogleDriveTestHarness.BuildServiceProvider(
            handler,
            delayProvider: delayProvider);
        var driveProvider = serviceProvider.GetRequiredService<IComicProviderRegistry>()
            .GetProvider(GoogleDriveProviderConstants.ProviderId);

        var ex = await Assert.ThrowsAnyAsync<MComicApplicationException>(() =>
            driveProvider.GetMetadataAsync(
                new ProviderContentReference(GoogleDriveProviderConstants.ProviderId, "perm_fail_comic"),
                TestContext.Current.CancellationToken));

        Assert.Equal(1, handler.CallCount);
        Assert.Empty(delayProvider.Delays);
        Assert.DoesNotContain(GoogleDriveTestHarness.TestApiKey, ex.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// Verifies that cancellation during a retry backoff delay immediately aborts retries with <see cref="OperationCanceledException"/>.
    /// </summary>
    [Fact]
    public async Task GetMetadataAsync_CancellationDuringRetryDelay_ThrowsOperationCanceledExceptionImmediately()
    {
        using var cts = new CancellationTokenSource();
        var delayProvider = new RecordingDelayProvider((_, token) =>
        {
            cts.Cancel();
            return Task.FromCanceled(cts.Token);
        });

        var handler = new StubHttpMessageHandler((_, _, _) =>
            Task.FromResult(StubHttpMessageHandler.DriveErrorResponse(
                HttpStatusCode.ServiceUnavailable,
                "backendError",
                "Temporary error.")));

        using var serviceProvider = GoogleDriveTestHarness.BuildServiceProvider(
            handler,
            delayProvider: delayProvider);
        var driveProvider = serviceProvider.GetRequiredService<IComicProviderRegistry>()
            .GetProvider(GoogleDriveProviderConstants.ProviderId);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            driveProvider.GetMetadataAsync(
                new ProviderContentReference(GoogleDriveProviderConstants.ProviderId, "cancel_during_retry"),
                cts.Token));

        Assert.Equal(1, handler.CallCount);
        Assert.Single(delayProvider.Delays);
    }

    /// <summary>
    /// Verifies that missing API key configuration fails fast with <see cref="ProviderAccessException"/> without issuing HTTP calls.
    /// </summary>
    [Fact]
    public async Task GetMetadataAsync_MissingApiKey_ThrowsProviderAccessExceptionWithoutHttpCall()
    {
        var handler = new StubHttpMessageHandler((_, _, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)));

        using var serviceProvider = GoogleDriveTestHarness.BuildServiceProvider(
            handler,
            configureOptions: options => options.ApiKey = null);

        var driveProvider = serviceProvider.GetRequiredService<IComicProviderRegistry>()
            .GetProvider(GoogleDriveProviderConstants.ProviderId);

        await Assert.ThrowsAsync<ProviderAccessException>(() =>
            driveProvider.GetMetadataAsync(
                new ProviderContentReference(GoogleDriveProviderConstants.ProviderId, "any_comic"),
                TestContext.Current.CancellationToken));

        Assert.Equal(0, handler.CallCount);
    }
}
