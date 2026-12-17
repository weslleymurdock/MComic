using System.Net;
using System.Text;
using MComic.Application.Abstractions.Common;
using MComic.Application.DependencyInjection;
using MComic.Infrastructure.DependencyInjection;
using MComic.Infrastructure.Providers.GoogleDrive;
using MComic.Infrastructure.Providers.GoogleDrive.Resilience;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace MComic.Infrastructure.Tests.TestHelpers;

/// <summary>
/// Configurable <see cref="HttpMessageHandler"/> test double recording outgoing requests and returning deterministic responses.
/// </summary>
/// <param name="handler">The asynchronous delegate producing an <see cref="HttpResponseMessage"/> for each request.</param>
internal sealed class StubHttpMessageHandler(
    Func<HttpRequestMessage, int, CancellationToken, Task<HttpResponseMessage>> handler) : HttpMessageHandler
{
    /// <summary>
    /// Stores the sequence of observed request URIs and headers for assertions.
    /// </summary>
    private readonly List<RecordedHttpRequest> _requests = [];

    /// <summary>
    /// Tracks the number of requests processed by this handler.
    /// </summary>
    private int _callCount;

    /// <summary>
    /// Gets the recorded requests sent through this handler.
    /// </summary>
    public IReadOnlyList<RecordedHttpRequest> Requests => _requests;

    /// <summary>
    /// Gets the total number of HTTP requests sent through this handler.
    /// </summary>
    public int CallCount => _callCount;

    /// <inheritdoc />
    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var attempt = Interlocked.Increment(ref _callCount);
        var resourceKeys = request.Headers.TryGetValues("X-Goog-Drive-Resource-Keys", out var values)
            ? string.Join(",", values)
            : null;

        _requests.Add(new RecordedHttpRequest(request.Method, request.RequestUri!, resourceKeys));
        return handler(request, attempt, cancellationToken);
    }

    /// <summary>
    /// Creates an <see cref="HttpResponseMessage"/> with a UTF-8 JSON body.
    /// </summary>
    /// <param name="statusCode">The HTTP status code.</param>
    /// <param name="json">The raw JSON payload.</param>
    /// <returns>A configured <see cref="HttpResponseMessage"/>.</returns>
    public static HttpResponseMessage JsonResponse(HttpStatusCode statusCode, string json)
    {
        return new HttpResponseMessage(statusCode)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };
    }

    /// <summary>
    /// Creates a structured Google Drive API v3 JSON error response.
    /// </summary>
    /// <param name="statusCode">The HTTP status code.</param>
    /// <param name="reason">The Google Drive error reason code.</param>
    /// <param name="message">The error message.</param>
    /// <returns>A configured <see cref="HttpResponseMessage"/>.</returns>
    public static HttpResponseMessage DriveErrorResponse(
        HttpStatusCode statusCode,
        string reason,
        string message)
    {
        var json = $$"""
        {
          "error": {
            "code": {{(int)statusCode}},
            "message": "{{message}}",
            "errors": [
              {
                "domain": "global",
                "reason": "{{reason}}",
                "message": "{{message}}"
              }
            ]
          }
        }
        """;

        return JsonResponse(statusCode, json);
    }
}

/// <summary>
/// Captures key metadata about an outgoing HTTP request observed by <see cref="StubHttpMessageHandler"/>.
/// </summary>
/// <param name="Method">The HTTP method.</param>
/// <param name="RequestUri">The absolute request URI.</param>
/// <param name="ResourceKeysHeader">The value of <c>X-Goog-Drive-Resource-Keys</c>, if present.</param>
internal sealed record RecordedHttpRequest(
    HttpMethod Method,
    Uri RequestUri,
    string? ResourceKeysHeader);

/// <summary>
/// Deterministic <see cref="IGoogleDriveDelayProvider"/> test double that records requested delays without sleeping.
/// </summary>
/// <param name="onDelay">An optional callback invoked whenever a delay is requested.</param>
internal sealed class RecordingDelayProvider(
    Func<TimeSpan, CancellationToken, Task>? onDelay = null) : IGoogleDriveDelayProvider
{
    /// <summary>
    /// Stores every delay duration requested by the retry policy.
    /// </summary>
    private readonly List<TimeSpan> _delays = [];

    /// <summary>
    /// Gets the ordered list of recorded retry delays.
    /// </summary>
    public IReadOnlyList<TimeSpan> Delays => _delays;

    /// <inheritdoc />
    public Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _delays.Add(delay);
        return onDelay is not null ? onDelay(delay, cancellationToken) : Task.CompletedTask;
    }
}

/// <summary>
/// Deterministic <see cref="IGoogleDriveJitterProvider"/> returning a fixed jitter multiplier.
/// </summary>
/// <param name="fixedFactor">The constant jitter factor in <c>[0.0, 1.0)</c>.</param>
internal sealed class FixedJitterProvider(double fixedFactor = 0.5) : IGoogleDriveJitterProvider
{
    /// <inheritdoc />
    public double NextJitterFactor() => fixedFactor;
}

/// <summary>
/// Deterministic <see cref="IDateTimeProvider"/> returning a fixed UTC timestamp.
/// </summary>
/// <param name="utcNow">The fixed UTC timestamp to return.</param>
internal sealed class FixedDateTimeProvider(DateTimeOffset utcNow) : IDateTimeProvider
{
    /// <inheritdoc />
    public DateTimeOffset UtcNow => utcNow;
}

/// <summary>
/// Factory helper building a fully wired DI <see cref="ServiceProvider"/> for Google Drive provider tests.
/// </summary>
internal static class GoogleDriveTestHarness
{
    /// <summary>
    /// The default fake API key used in automated tests.
    /// </summary>
    public const string TestApiKey = "test-api-key-do-not-log";

    /// <summary>
    /// Builds a validated <see cref="ServiceProvider"/> configured with mocked HTTP and deterministic retry delays.
    /// </summary>
    /// <param name="httpHandler">The mocked HTTP message handler.</param>
    /// <param name="configureOptions">Optional delegate customizing <see cref="GoogleDriveProviderOptions"/>.</param>
    /// <param name="delayProvider">Optional custom delay provider; defaults to <see cref="RecordingDelayProvider"/>.</param>
    /// <param name="fixedNow">Optional fixed UTC timestamp for <see cref="IDateTimeProvider"/>.</param>
    /// <returns>The constructed <see cref="ServiceProvider"/>.</returns>
    public static ServiceProvider BuildServiceProvider(
        HttpMessageHandler httpHandler,
        Action<GoogleDriveProviderOptions>? configureOptions = null,
        IGoogleDriveDelayProvider? delayProvider = null,
        DateTimeOffset? fixedNow = null)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMComicApplication();
        services.AddMComicInfrastructure(options =>
        {
            options.ApiKey = TestApiKey;
            options.MaxRetryAttempts = 3;
            options.InitialRetryDelay = TimeSpan.FromMilliseconds(100);
            options.MaxRetryDelay = TimeSpan.FromSeconds(5);
            configureOptions?.Invoke(options);
        });

        services.Replace(ServiceDescriptor.Singleton<IDateTimeProvider>(
            new FixedDateTimeProvider(fixedNow ?? new DateTimeOffset(2026, 5, 1, 12, 0, 0, TimeSpan.Zero))));
        services.Replace(ServiceDescriptor.Singleton<IGoogleDriveDelayProvider>(
            delayProvider ?? new RecordingDelayProvider()));
        services.Replace(ServiceDescriptor.Singleton<IGoogleDriveJitterProvider>(
            new FixedJitterProvider(0.5)));

        services.AddHttpClient(GoogleDriveProviderConstants.HttpClientName)
            .ConfigurePrimaryHttpMessageHandler(() => httpHandler);

        return services.BuildServiceProvider(validateScopes: true);
    }
}
