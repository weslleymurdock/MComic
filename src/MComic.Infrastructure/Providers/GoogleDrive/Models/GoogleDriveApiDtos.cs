using System.Text.Json.Serialization;

namespace MComic.Infrastructure.Providers.GoogleDrive.Models;

/// <summary>
/// Represents a file or folder resource returned by Google Drive API v3.
/// </summary>
public sealed class GoogleDriveFileDto
{
    /// <summary>
    /// Gets or sets the unique Google Drive file or folder identifier.
    /// </summary>
    [JsonPropertyName("id")]
    public string? Id { get; set; }

    /// <summary>
    /// Gets or sets the display name of the file or folder.
    /// </summary>
    [JsonPropertyName("name")]
    public string? Name { get; set; }

    /// <summary>
    /// Gets or sets the MIME type reported by Google Drive.
    /// </summary>
    [JsonPropertyName("mimeType")]
    public string? MimeType { get; set; }

    /// <summary>
    /// Gets or sets the optional file size in bytes. Google Drive API v3 serializes 64-bit sizes as strings.
    /// </summary>
    [JsonPropertyName("size")]
    [JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)]
    public long? Size { get; set; }

    /// <summary>
    /// Gets or sets the last modified timestamp of the file or folder.
    /// </summary>
    [JsonPropertyName("modifiedTime")]
    public DateTimeOffset? ModifiedTime { get; set; }

    /// <summary>
    /// Gets or sets the identifiers of the parent folders containing this item.
    /// </summary>
    [JsonPropertyName("parents")]
    public IReadOnlyList<string>? Parents { get; set; }

    /// <summary>
    /// Gets or sets the web URL for viewing the item in Google Drive.
    /// </summary>
    [JsonPropertyName("webViewLink")]
    public string? WebViewLink { get; set; }

    /// <summary>
    /// Gets or sets the optional direct content download URL reported by Google Drive.
    /// </summary>
    [JsonPropertyName("webContentLink")]
    public string? WebContentLink { get; set; }

    /// <summary>
    /// Gets or sets the MD5 checksum of the file content, when available.
    /// </summary>
    [JsonPropertyName("md5Checksum")]
    public string? Md5Checksum { get; set; }

    /// <summary>
    /// Gets or sets the optional user-supplied description of the file or folder.
    /// </summary>
    [JsonPropertyName("description")]
    public string? Description { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the item has been moved to the trash.
    /// </summary>
    [JsonPropertyName("trashed")]
    public bool? Trashed { get; set; }

    /// <summary>
    /// Gets or sets capability flags reported by Google Drive for the current caller.
    /// </summary>
    [JsonPropertyName("capabilities")]
    public GoogleDriveCapabilitiesDto? Capabilities { get; set; }

    /// <summary>
    /// Gets or sets shortcut target details when the item is a Google Drive shortcut.
    /// </summary>
    [JsonPropertyName("shortcutDetails")]
    public GoogleDriveShortcutDetailsDto? ShortcutDetails { get; set; }

    /// <summary>
    /// Gets or sets image dimension metadata when the item is an image file.
    /// </summary>
    [JsonPropertyName("imageMediaMetadata")]
    public GoogleDriveImageMediaMetadataDto? ImageMediaMetadata { get; set; }
}

/// <summary>
/// Represents access capabilities reported for a Google Drive resource.
/// </summary>
public sealed class GoogleDriveCapabilitiesDto
{
    /// <summary>
    /// Gets or sets a value indicating whether the resource can be downloaded.
    /// </summary>
    [JsonPropertyName("canDownload")]
    public bool? CanDownload { get; set; }
}

/// <summary>
/// Represents target metadata for a Google Drive shortcut item.
/// </summary>
public sealed class GoogleDriveShortcutDetailsDto
{
    /// <summary>
    /// Gets or sets the identifier of the target file or folder.
    /// </summary>
    [JsonPropertyName("targetId")]
    public string? TargetId { get; set; }

    /// <summary>
    /// Gets or sets the MIME type of the target file or folder.
    /// </summary>
    [JsonPropertyName("targetMimeType")]
    public string? TargetMimeType { get; set; }
}

/// <summary>
/// Represents basic image media dimensions returned by Google Drive API v3.
/// </summary>
public sealed class GoogleDriveImageMediaMetadataDto
{
    /// <summary>
    /// Gets or sets the width of the image in pixels.
    /// </summary>
    [JsonPropertyName("width")]
    public int? Width { get; set; }

    /// <summary>
    /// Gets or sets the height of the image in pixels.
    /// </summary>
    [JsonPropertyName("height")]
    public int? Height { get; set; }
}

/// <summary>
/// Represents a paginated file listing response returned by Google Drive API v3.
/// </summary>
public sealed class GoogleDriveFileListResponseDto
{
    /// <summary>
    /// Gets or sets the continuation token for retrieving the next page of results.
    /// </summary>
    [JsonPropertyName("nextPageToken")]
    public string? NextPageToken { get; set; }

    /// <summary>
    /// Gets or sets the list of files and folders returned on the current page.
    /// </summary>
    [JsonPropertyName("files")]
    public IReadOnlyList<GoogleDriveFileDto>? Files { get; set; }
}

/// <summary>
/// Represents the top-level JSON error envelope returned by Google Drive API v3.
/// </summary>
public sealed class GoogleDriveApiErrorResponseDto
{
    /// <summary>
    /// Gets or sets the structured error body returned by Google Drive.
    /// </summary>
    [JsonPropertyName("error")]
    public GoogleDriveApiErrorBodyDto? Error { get; set; }
}

/// <summary>
/// Represents the structured error payload inside a Google Drive API v3 error response.
/// </summary>
public sealed class GoogleDriveApiErrorBodyDto
{
    /// <summary>
    /// Gets or sets the HTTP status code reported by the API.
    /// </summary>
    [JsonPropertyName("code")]
    public int? Code { get; set; }

    /// <summary>
    /// Gets or sets the error message returned by Google Drive.
    /// </summary>
    [JsonPropertyName("message")]
    public string? Message { get; set; }

    /// <summary>
    /// Gets or sets the detailed error entries explaining the failure reason.
    /// </summary>
    [JsonPropertyName("errors")]
    public IReadOnlyList<GoogleDriveApiErrorItemDto>? Errors { get; set; }
}

/// <summary>
/// Represents an individual error entry inside a Google Drive API v3 error payload.
/// </summary>
public sealed class GoogleDriveApiErrorItemDto
{
    /// <summary>
    /// Gets or sets the domain of the error (for example, <c>global</c> or <c>usageLimits</c>).
    /// </summary>
    [JsonPropertyName("domain")]
    public string? Domain { get; set; }

    /// <summary>
    /// Gets or sets the machine-readable Google Drive error reason (for example, <c>rateLimitExceeded</c> or <c>notFound</c>).
    /// </summary>
    [JsonPropertyName("reason")]
    public string? Reason { get; set; }

    /// <summary>
    /// Gets or sets the detail message for this error entry.
    /// </summary>
    [JsonPropertyName("message")]
    public string? Message { get; set; }
}

/// <summary>
/// Represents a streaming Google Drive file download along with optional response content metadata.
/// </summary>
/// <param name="Stream">The readable response stream. Disposing this wrapper or stream releases the underlying HTTP response.</param>
/// <param name="ContentLength">The expected content length in bytes from HTTP headers, if available.</param>
/// <param name="ContentType">The HTTP response MIME content type, if available.</param>
public sealed record GoogleDriveContentStream(
    Stream Stream,
    long? ContentLength,
    string? ContentType);
