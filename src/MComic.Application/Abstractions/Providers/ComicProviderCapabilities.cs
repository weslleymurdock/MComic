namespace MComic.Application.Abstractions.Providers;

/// <summary>
/// Describes the functional capabilities and configuration requirements exposed by a content provider.
/// </summary>
[Flags]
public enum ComicProviderCapabilities
{
    /// <summary>
    /// Indicates that the provider declares no optional capabilities.
    /// </summary>
    None = 0,

    /// <summary>
    /// Indicates that the provider supports discovering collections and comics from a public folder link or identifier.
    /// </summary>
    PublicFolderDiscovery = 1 << 0,

    /// <summary>
    /// Indicates that the provider supports discovering a single comic from a direct public file link or identifier.
    /// </summary>
    DirectFileDiscovery = 1 << 1,

    /// <summary>
    /// Indicates that the provider supports retrieving remote publication or file metadata.
    /// </summary>
    MetadataRetrieval = 1 << 2,

    /// <summary>
    /// Indicates that the provider supports streaming comic content on demand.
    /// </summary>
    ContentStreaming = 1 << 3,

    /// <summary>
    /// Indicates that the provider supports chunked offline downloads with progress reporting.
    /// </summary>
    OfflineDownload = 1 << 4,

    /// <summary>
    /// Indicates that the user can configure a non-sensitive default public link for this provider.
    /// </summary>
    ConfigurablePublicLink = 1 << 5,

    /// <summary>
    /// Indicates that the provider requires an externally supplied API key before remote requests can succeed.
    /// </summary>
    RequiresApiKey = 1 << 6,
}
