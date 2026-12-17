namespace MComic.Infrastructure.Providers.GoogleDrive;

/// <summary>
/// Represents a validated Google Drive resource identifier parsed from a public URL or raw identifier.
/// </summary>
/// <param name="ResourceId">The extracted and validated Google Drive file or folder identifier.</param>
/// <param name="Kind">The resource kind inferred from the input URL format.</param>
/// <param name="CanonicalUri">The canonical Google Drive web URI for the resource, when available.</param>
/// <param name="ResourceKey">An optional Google Drive resource key extracted from sharing URL query parameters.</param>
public sealed record GoogleDriveParsedResource(
    string ResourceId,
    GoogleDriveResourceKind Kind,
    Uri? CanonicalUri = null,
    string? ResourceKey = null);
