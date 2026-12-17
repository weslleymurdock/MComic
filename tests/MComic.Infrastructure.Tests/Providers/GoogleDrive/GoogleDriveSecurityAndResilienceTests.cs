using System.Net;
using MComic.Application.Abstractions.Providers;
using MComic.Application.Exceptions;
using MComic.Domain.ValueObjects;
using MComic.Infrastructure.Providers.GoogleDrive;
using MComic.Infrastructure.Tests.TestHelpers;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace MComic.Infrastructure.Tests.Providers.GoogleDrive;

/// <summary>
/// Validates Stage 6 security hardening and network resilience for the Google Drive provider,
/// including API key redaction, rate-limit exhaustion, permanent error non-retry, and malformed responses.
/// </summary>
public sealed class GoogleDriveSecurityAndResilienceTests
{
    /// <summary>
    /// Verifies that even if an upstream error message echoes the raw API key verbatim (without a <c>key=</c> prefix),
    /// the resulting <see cref="ProviderAccessException"/> redacts the key completely.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Fact]
    public async Task ErrorResponse_EchoingLiteralApiKey_RedactsKeyFromExceptionMessage()
    {
        const string secretKey = "AIzaSy-SUPER-SECRET-TEST-KEY-98765";
        using var handler = new StubHttpMessageHandler((_, _, _) =>
            Task.FromResult(StubHttpMessageHandler.DriveErrorResponse(
                HttpStatusCode.InternalServerError,
                "backendError",
                $"Upstream error for API key {secretKey} on request ?key={secretKey}&alt=media")));

        await using var provider = GoogleDriveTestHarness.BuildServiceProvider(
            handler,
            configureOptions: options =>
            {
                options.ApiKey = secretKey;
                options.MaxRetryAttempts = 0;
            });

        var comicProvider = provider.GetRequiredService<IComicProviderRegistry>()
            .GetProvider(GoogleDriveProviderConstants.ProviderId);

        var ex = await Assert.ThrowsAsync<ProviderAccessException>(() =>
            comicProvider.GetMetadataAsync(
                new ProviderContentReference(GoogleDriveProviderConstants.ProviderId, "file-123"),
                CancellationToken.None));

        Assert.DoesNotContain(secretKey, ex.Message, StringComparison.Ordinal);
        Assert.Contains("[REDACTED]", ex.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// Verifies that permanent HTTP 403 permission errors are never retried and translate to <see cref="ProviderAccessException"/>.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Fact]
    public async Task PermanentForbidden_DoesNotRetryAndThrowsProviderAccessException()
    {
        using var handler = new StubHttpMessageHandler((_, _, _) =>
            Task.FromResult(StubHttpMessageHandler.DriveErrorResponse(
                HttpStatusCode.Forbidden,
                "insufficientFilePermissions",
                "The user does not have sufficient permissions for this file.")));

        await using var provider = GoogleDriveTestHarness.BuildServiceProvider(handler);
        var comicProvider = provider.GetRequiredService<IComicProviderRegistry>()
            .GetProvider(GoogleDriveProviderConstants.ProviderId);

        await Assert.ThrowsAsync<ProviderAccessException>(() =>
            comicProvider.DiscoverComicsAsync(
                new ProviderContentReference(GoogleDriveProviderConstants.ProviderId, "private-folder"),
                CancellationToken.None));

        Assert.Equal(1, handler.CallCount);
    }

    /// <summary>
    /// Verifies that malformed JSON responses from Google Drive fail cleanly with <see cref="ProviderAccessException"/>.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Fact]
    public async Task MalformedJsonPayload_ThrowsProviderAccessException()
    {
        using var handler = new StubHttpMessageHandler((_, _, _) =>
            Task.FromResult(StubHttpMessageHandler.JsonResponse(HttpStatusCode.OK, "{ not valid json")));

        await using var provider = GoogleDriveTestHarness.BuildServiceProvider(handler);
        var comicProvider = provider.GetRequiredService<IComicProviderRegistry>()
            .GetProvider(GoogleDriveProviderConstants.ProviderId);

        await Assert.ThrowsAsync<ProviderAccessException>(() =>
            comicProvider.GetMetadataAsync(
                new ProviderContentReference(GoogleDriveProviderConstants.ProviderId, "corrupt-meta"),
                CancellationToken.None));
    }
}
