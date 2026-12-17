using System.Text.RegularExpressions;
using MComic.Application.Exceptions;
using MComic.Domain.ValueObjects;

namespace MComic.Infrastructure.Providers.GoogleDrive;

/// <summary>
/// Parses and validates public Google Drive sharing URLs, direct download URLs, and raw Drive resource identifiers.
/// </summary>
public sealed partial class GoogleDriveUrlParser : IGoogleDriveUrlParser
{
    /// <summary>
    /// Defines the set of recognized Google Drive hosts accepted for public URLs.
    /// </summary>
    private static readonly HashSet<string> AllowedHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "drive.google.com",
        "drive.usercontent.google.com",
    };

    /// <inheritdoc />
    public GoogleDriveParsedResource Parse(string input)
    {
        if (TryParseInternal(input, out var parsed, out var errorMessage) && parsed is not null)
        {
            return parsed;
        }

        throw new ValidationException(errorMessage ?? "The specified Google Drive URL or identifier is invalid.");
    }

    /// <inheritdoc />
    public bool TryParse(string? input, out GoogleDriveParsedResource? parsedResource)
    {
        return TryParseInternal(input, out parsedResource, out _);
    }

    /// <inheritdoc />
    public GoogleDriveParsedResource ParseReference(ProviderContentReference reference)
    {
        ArgumentNullException.ThrowIfNull(reference);

        if (!string.Equals(reference.ProviderId, GoogleDriveProviderConstants.ProviderId, StringComparison.OrdinalIgnoreCase))
        {
            throw new ValidationException(
                $"Provider reference targets '{reference.ProviderId}', but expected '{GoogleDriveProviderConstants.ProviderId}'.");
        }

        if (LooksLikeUri(reference.ResourceId))
        {
            return Parse(reference.ResourceId);
        }

        if (reference.SourceUri is not null)
        {
            var fromUri = Parse(reference.SourceUri.AbsoluteUri);
            if (IsValidIdentifier(reference.ResourceId) &&
                !string.Equals(fromUri.ResourceId, reference.ResourceId, StringComparison.Ordinal))
            {
                return fromUri with { ResourceId = reference.ResourceId.Trim() };
            }

            return fromUri;
        }

        return Parse(reference.ResourceId);
    }

    /// <summary>
    /// Attempts to parse either a Google Drive URL or a raw Google Drive identifier and produces a diagnostic error message on failure.
    /// </summary>
    /// <param name="input">The raw input string.</param>
    /// <param name="parsedResource">The parsed resource on success.</param>
    /// <param name="errorMessage">The validation error message on failure.</param>
    /// <returns><see langword="true"/> if parsing succeeded; otherwise, <see langword="false"/>.</returns>
    private static bool TryParseInternal(
        string? input,
        out GoogleDriveParsedResource? parsedResource,
        out string? errorMessage)
    {
        parsedResource = null;
        errorMessage = null;

        if (string.IsNullOrWhiteSpace(input))
        {
            errorMessage = "Google Drive URL or identifier cannot be null, empty, or whitespace.";
            return false;
        }

        var trimmed = input.Trim();

        if (LooksLikeUri(trimmed))
        {
            return TryParseUri(trimmed, out parsedResource, out errorMessage);
        }

        if (IsValidIdentifier(trimmed))
        {
            parsedResource = new GoogleDriveParsedResource(
                trimmed,
                GoogleDriveResourceKind.Unknown,
                BuildCanonicalUri(trimmed, GoogleDriveResourceKind.Unknown),
                ResourceKey: null);
            return true;
        }

        errorMessage = "The provided value is neither a supported Google Drive URL nor a valid Google Drive identifier.";
        return false;
    }

    /// <summary>
    /// Parses a candidate URI string and extracts the Google Drive identifier, resource kind, and optional resource key.
    /// </summary>
    /// <param name="uriText">The URI string to parse.</param>
    /// <param name="parsedResource">The parsed resource on success.</param>
    /// <param name="errorMessage">The validation error message on failure.</param>
    /// <returns><see langword="true"/> if the URI is a supported Google Drive URL with a valid identifier; otherwise, <see langword="false"/>.</returns>
    private static bool TryParseUri(
        string uriText,
        out GoogleDriveParsedResource? parsedResource,
        out string? errorMessage)
    {
        parsedResource = null;
        errorMessage = null;

        if (!Uri.TryCreate(uriText, UriKind.Absolute, out var uri))
        {
            errorMessage = "Google Drive URL is not a valid absolute URI.";
            return false;
        }

        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase))
        {
            errorMessage = "Google Drive URL must use HTTP or HTTPS.";
            return false;
        }

        if (!AllowedHosts.Contains(uri.Host))
        {
            errorMessage = $"Host '{uri.Host}' is not a supported Google Drive host.";
            return false;
        }

        var queryParameters = ParseQueryParameters(uri.Query);
        var resourceKey = ExtractValidResourceKey(queryParameters);
        var segments = uri.AbsolutePath
            .Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        if (TryExtractFromPath(segments, out var pathId, out var pathKind))
        {
            if (!IsValidIdentifier(pathId))
            {
                errorMessage = "The Google Drive identifier in the URL path is invalid.";
                return false;
            }

            parsedResource = new GoogleDriveParsedResource(
                pathId,
                pathKind,
                BuildCanonicalUri(pathId, pathKind),
                resourceKey);
            return true;
        }

        if (TryExtractFromQuery(uri.Host, segments, queryParameters, out var queryId, out var queryKind))
        {
            if (!IsValidIdentifier(queryId))
            {
                errorMessage = "The Google Drive identifier in the URL query string is invalid.";
                return false;
            }

            parsedResource = new GoogleDriveParsedResource(
                queryId,
                queryKind,
                BuildCanonicalUri(queryId, queryKind),
                resourceKey);
            return true;
        }

        errorMessage = "The Google Drive URL does not contain a recognizable file or folder identifier.";
        return false;
    }

    /// <summary>
    /// Attempts to extract a Google Drive resource identifier and kind from URL path segments.
    /// </summary>
    /// <param name="segments">The normalized path segments of the URL.</param>
    /// <param name="resourceId">The extracted resource identifier when matched.</param>
    /// <param name="kind">The inferred resource kind when matched.</param>
    /// <returns><see langword="true"/> if a recognized path pattern matched; otherwise, <see langword="false"/>.</returns>
    private static bool TryExtractFromPath(
        string[] segments,
        out string resourceId,
        out GoogleDriveResourceKind kind)
    {
        resourceId = string.Empty;
        kind = GoogleDriveResourceKind.Unknown;

        if (segments.Length < 2)
        {
            return false;
        }

        // Matches /drive/folders/{id}, /drive/u/0/folders/{id}, /drive/mobile/folders/{id}, /folders/{id}.
        for (var i = 0; i < segments.Length - 1; i++)
        {
            if (string.Equals(segments[i], "folders", StringComparison.OrdinalIgnoreCase))
            {
                resourceId = Uri.UnescapeDataString(segments[i + 1]);
                kind = GoogleDriveResourceKind.Folder;
                return true;
            }
        }

        // Matches /file/d/{id}/..., /file/u/0/d/{id}/...
        if (string.Equals(segments[0], "file", StringComparison.OrdinalIgnoreCase))
        {
            for (var i = 1; i < segments.Length - 1; i++)
            {
                if (string.Equals(segments[i], "d", StringComparison.OrdinalIgnoreCase))
                {
                    resourceId = Uri.UnescapeDataString(segments[i + 1]);
                    kind = GoogleDriveResourceKind.File;
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Attempts to extract a Google Drive resource identifier and kind from query parameters.
    /// </summary>
    /// <param name="host">The URL host name.</param>
    /// <param name="segments">The normalized path segments of the URL.</param>
    /// <param name="queryParameters">The parsed query parameters.</param>
    /// <param name="resourceId">The extracted resource identifier when matched.</param>
    /// <param name="kind">The inferred resource kind when matched.</param>
    /// <returns><see langword="true"/> if a recognized query parameter pattern matched; otherwise, <see langword="false"/>.</returns>
    private static bool TryExtractFromQuery(
        string host,
        string[] segments,
        Dictionary<string, string> queryParameters,
        out string resourceId,
        out GoogleDriveResourceKind kind)
    {
        resourceId = string.Empty;
        kind = GoogleDriveResourceKind.Unknown;

        if (!queryParameters.TryGetValue("id", out var idValue) || string.IsNullOrWhiteSpace(idValue))
        {
            return false;
        }

        var lastSegment = segments.Length > 0 ? segments[^1] : string.Empty;

        if (string.Equals(lastSegment, "folderview", StringComparison.OrdinalIgnoreCase))
        {
            resourceId = idValue;
            kind = GoogleDriveResourceKind.Folder;
            return true;
        }

        if (string.Equals(lastSegment, "uc", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(lastSegment, "download", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(host, "drive.usercontent.google.com", StringComparison.OrdinalIgnoreCase))
        {
            resourceId = idValue;
            kind = GoogleDriveResourceKind.DirectDownload;
            return true;
        }

        if (string.Equals(lastSegment, "open", StringComparison.OrdinalIgnoreCase))
        {
            resourceId = idValue;
            kind = GoogleDriveResourceKind.Unknown;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Parses a URL query string into a case-insensitive dictionary, keeping the first non-empty value for each key.
    /// </summary>
    /// <param name="query">The raw query string (with or without a leading <c>?</c>).</param>
    /// <returns>A dictionary mapping query parameter names to decoded values.</returns>
    private static Dictionary<string, string> ParseQueryParameters(string query)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(query))
        {
            return result;
        }

        var span = query.AsSpan();
        if (span.Length > 0 && span[0] == '?')
        {
            span = span[1..];
        }

        var pairs = span.ToString().Split('&', StringSplitOptions.RemoveEmptyEntries);
        foreach (var pair in pairs)
        {
            var separatorIndex = pair.IndexOf('=');
            if (separatorIndex <= 0)
            {
                continue;
            }

            var key = Uri.UnescapeDataString(pair[..separatorIndex]).Trim();
            var value = Uri.UnescapeDataString(pair[(separatorIndex + 1)..]).Trim();

            if (!string.IsNullOrEmpty(key) && !result.ContainsKey(key))
            {
                result[key] = value;
            }
        }

        return result;
    }

    /// <summary>
    /// Extracts and validates an optional Google Drive <c>resourcekey</c> query parameter.
    /// </summary>
    /// <param name="queryParameters">The parsed query parameters.</param>
    /// <returns>The validated resource key, or <see langword="null"/> if absent or invalid.</returns>
    private static string? ExtractValidResourceKey(Dictionary<string, string> queryParameters)
    {
        if (!queryParameters.TryGetValue("resourcekey", out var key) || string.IsNullOrWhiteSpace(key))
        {
            return null;
        }

        var trimmed = key.Trim();
        return ResourceKeyRegex().IsMatch(trimmed) ? trimmed : null;
    }

    /// <summary>
    /// Determines whether the input string looks like a URI rather than a raw Google Drive identifier.
    /// </summary>
    /// <param name="value">The trimmed input value.</param>
    /// <returns><see langword="true"/> if the string appears to be a URI; otherwise, <see langword="false"/>.</returns>
    private static bool LooksLikeUri(string value)
    {
        return value.Contains("://", StringComparison.Ordinal) ||
               value.Contains('/', StringComparison.Ordinal) ||
               value.Contains('?', StringComparison.Ordinal) ||
               value.Contains('.', StringComparison.Ordinal);
    }

    /// <summary>
    /// Validates that a Google Drive identifier contains only allowed characters and safe length bounds.
    /// </summary>
    /// <param name="identifier">The candidate identifier.</param>
    /// <returns><see langword="true"/> if the identifier is syntactically valid; otherwise, <see langword="false"/>.</returns>
    private static bool IsValidIdentifier(string? identifier)
    {
        return !string.IsNullOrWhiteSpace(identifier) && DriveIdRegex().IsMatch(identifier.Trim());
    }

    /// <summary>
    /// Builds a canonical Google Drive web URI for the specified identifier and resource kind.
    /// </summary>
    /// <param name="resourceId">The validated resource identifier.</param>
    /// <param name="kind">The resource kind.</param>
    /// <returns>A canonical <see cref="Uri"/> pointing to the resource on Google Drive.</returns>
    private static Uri BuildCanonicalUri(string resourceId, GoogleDriveResourceKind kind)
    {
        var escapedId = Uri.EscapeDataString(resourceId);
        return kind switch
        {
            GoogleDriveResourceKind.Folder => new Uri($"https://drive.google.com/drive/folders/{escapedId}"),
            GoogleDriveResourceKind.File or GoogleDriveResourceKind.DirectDownload => new Uri($"https://drive.google.com/file/d/{escapedId}/view"),
            _ => new Uri($"https://drive.google.com/open?id={escapedId}"),
        };
    }

    /// <summary>
    /// Matches syntactically valid Google Drive resource identifiers (<c>3..128</c> URL-safe base64/slug characters).
    /// </summary>
    /// <returns>The compiled regular expression.</returns>
    [GeneratedRegex("^[A-Za-z0-9_-]{3,128}$", RegexOptions.CultureInvariant)]
    private static partial Regex DriveIdRegex();

    /// <summary>
    /// Matches syntactically valid Google Drive resource keys.
    /// </summary>
    /// <returns>The compiled regular expression.</returns>
    [GeneratedRegex("^[A-Za-z0-9_-]{4,128}$", RegexOptions.CultureInvariant)]
    private static partial Regex ResourceKeyRegex();
}
