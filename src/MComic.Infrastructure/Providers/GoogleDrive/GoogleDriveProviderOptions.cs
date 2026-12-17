using MComic.Application.Exceptions;

namespace MComic.Infrastructure.Providers.GoogleDrive;

/// <summary>
/// Represents strongly typed configuration options for the Google Drive public content provider.
/// </summary>
public sealed class GoogleDriveProviderOptions
{
    /// <summary>
    /// Gets or sets the Google Drive API v3 base URL.
    /// </summary>
    public string BaseUrl { get; set; } = GoogleDriveProviderConstants.DefaultApiBaseUrl;

    /// <summary>
    /// Gets or sets the Google API key used for unauthenticated public Google Drive API v3 requests.
    /// </summary>
    /// <remarks>
    /// This value must be supplied through external configuration at runtime and must never be hardcoded or logged.
    /// </remarks>
    public string? ApiKey { get; set; }

    /// <summary>
    /// Gets or sets an optional default public root folder identifier or sharing URL used when collection discovery
    /// is invoked without an explicit root reference.
    /// </summary>
    public string? DefaultRootFolderId { get; set; }

    /// <summary>
    /// Gets or sets the maximum number of items requested per page when listing folder contents (<c>1</c> to <c>1000</c>).
    /// </summary>
    public int PageSize { get; set; } = 100;

    /// <summary>
    /// Gets or sets the maximum folder recursion depth during discovery (<c>1</c> to <c>20</c>).
    /// </summary>
    public int MaxDiscoveryDepth { get; set; } = 5;

    /// <summary>
    /// Gets or sets the maximum number of retry attempts for transient API or network failures (<c>0</c> to <c>10</c>).
    /// </summary>
    public int MaxRetryAttempts { get; set; } = 3;

    /// <summary>
    /// Gets or sets the initial base delay before the first retry attempt.
    /// </summary>
    public TimeSpan InitialRetryDelay { get; set; } = TimeSpan.FromMilliseconds(250);

    /// <summary>
    /// Gets or sets the maximum cap applied to retry delays, including server-supplied <c>Retry-After</c> durations.
    /// </summary>
    public TimeSpan MaxRetryDelay { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Gets or sets the timeout applied to individual HTTP requests sent to Google Drive API v3.
    /// </summary>
    public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Gets or sets the buffer size in bytes used when streaming downloaded content to a destination stream.
    /// </summary>
    public int DownloadBufferSize { get; set; } = 81920;

    /// <summary>
    /// Validates the configured option values and throws a <see cref="ValidationException"/> when any setting is invalid.
    /// </summary>
    /// <exception cref="ValidationException">Thrown when one or more option values are outside their valid bounds.</exception>
    public void Validate()
    {
        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(BaseUrl) ||
            !Uri.TryCreate(BaseUrl, UriKind.Absolute, out var parsedBaseUrl) ||
            (parsedBaseUrl.Scheme != Uri.UriSchemeHttps && parsedBaseUrl.Scheme != Uri.UriSchemeHttp))
        {
            errors.Add("BaseUrl must be a valid absolute HTTP or HTTPS URI.");
        }

        if (PageSize is < 1 or > 1000)
        {
            errors.Add("PageSize must be between 1 and 1000.");
        }

        if (MaxDiscoveryDepth is < 1 or > 20)
        {
            errors.Add("MaxDiscoveryDepth must be between 1 and 20.");
        }

        if (MaxRetryAttempts is < 0 or > 10)
        {
            errors.Add("MaxRetryAttempts must be between 0 and 10.");
        }

        if (InitialRetryDelay < TimeSpan.Zero)
        {
            errors.Add("InitialRetryDelay cannot be negative.");
        }

        if (MaxRetryDelay < InitialRetryDelay)
        {
            errors.Add("MaxRetryDelay must be greater than or equal to InitialRetryDelay.");
        }

        if (RequestTimeout <= TimeSpan.Zero)
        {
            errors.Add("RequestTimeout must be greater than zero.");
        }

        if (DownloadBufferSize is < 1024 or > 4 * 1024 * 1024)
        {
            errors.Add("DownloadBufferSize must be between 1024 and 4194304 bytes.");
        }

        if (errors.Count > 0)
        {
            throw new ValidationException("Google Drive provider configuration is invalid.", errors);
        }
    }
}
