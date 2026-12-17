using MComic.Application.Exceptions;
using MComic.Domain.ValueObjects;

namespace MComic.Infrastructure.Providers.GoogleDrive;

/// <summary>
/// Parses and validates public Google Drive URLs and resource identifiers.
/// </summary>
public interface IGoogleDriveUrlParser
{
    /// <summary>
    /// Parses a public Google Drive URL or raw identifier into a validated <see cref="GoogleDriveParsedResource"/>.
    /// </summary>
    /// <param name="input">The Google Drive URL or raw resource identifier.</param>
    /// <returns>The parsed and validated Google Drive resource descriptor.</returns>
    /// <exception cref="ValidationException">Thrown when <paramref name="input"/> is empty, malformed, unsupported, or missing a valid identifier.</exception>
    GoogleDriveParsedResource Parse(string input);

    /// <summary>
    /// Attempts to parse a public Google Drive URL or raw identifier without throwing on invalid input.
    /// </summary>
    /// <param name="input">The Google Drive URL or raw resource identifier.</param>
    /// <param name="parsedResource">The parsed resource when successful; otherwise, <see langword="null"/>.</param>
    /// <returns><see langword="true"/> if parsing succeeded; otherwise, <see langword="false"/>.</returns>
    bool TryParse(string? input, out GoogleDriveParsedResource? parsedResource);

    /// <summary>
    /// Resolves and validates a <see cref="ProviderContentReference"/> targeting the Google Drive provider.
    /// </summary>
    /// <param name="reference">The provider content reference to resolve.</param>
    /// <returns>The parsed Google Drive resource descriptor.</returns>
    /// <exception cref="ValidationException">Thrown when <paramref name="reference"/> belongs to another provider or contains an invalid Google Drive identifier or URI.</exception>
    GoogleDriveParsedResource ParseReference(ProviderContentReference reference);
}
