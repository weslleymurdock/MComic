using MComic.Domain.Enums;
using MComic.Domain.Exceptions;

namespace MComic.Domain.ValueObjects;

/// <summary>
/// Provides helper methods for resolving and validating <see cref="ComicFormat"/> values.
/// </summary>
public static class ComicFormatResolver
{
    /// <summary>
    /// Determines whether the specified <see cref="ComicFormat"/> is defined and supported.
    /// </summary>
    /// <param name="format">The comic format to validate.</param>
    /// <returns><see langword="true"/> if the format is a supported <see cref="ComicFormat"/>; otherwise, <see langword="false"/>.</returns>
    public static bool IsSupported(ComicFormat format)
    {
        return format is not ComicFormat.Unknown && Enum.IsDefined(format);
    }

    /// <summary>
    /// Validates that the specified <see cref="ComicFormat"/> is supported.
    /// </summary>
    /// <param name="format">The comic format to validate.</param>
    /// <param name="propertyName">The name of the property or parameter being validated.</param>
    /// <returns>The validated <see cref="ComicFormat"/>.</returns>
    /// <exception cref="DomainValidationException">Thrown when <paramref name="format"/> is unsupported or undefined.</exception>
    public static ComicFormat EnsureSupported(ComicFormat format, string propertyName = "format")
    {
        if (!IsSupported(format))
        {
            throw new DomainValidationException(
                $"Comic format '{format}' is not supported.",
                propertyName);
        }

        return format;
    }

    /// <summary>
    /// Resolves a <see cref="ComicFormat"/> from a file name or file extension.
    /// </summary>
    /// <param name="fileNameOrExtension">The file name or extension (for example, <c>issue01.cbz</c> or <c>.pdf</c>).</param>
    /// <returns>The resolved <see cref="ComicFormat"/>, or <see cref="ComicFormat.Unknown"/> if not recognized.</returns>
    public static ComicFormat FromFileExtension(string? fileNameOrExtension)
    {
        if (string.IsNullOrWhiteSpace(fileNameOrExtension))
        {
            return ComicFormat.Unknown;
        }

        var extension = Path.GetExtension(fileNameOrExtension.Trim());
        if (string.IsNullOrEmpty(extension))
        {
            return ComicFormat.Unknown;
        }

        return extension.ToLowerInvariant() switch
        {
            ".cbz" => ComicFormat.Cbz,
            ".cbr" => ComicFormat.Cbr,
            ".cb7" => ComicFormat.Cb7,
            ".cbt" => ComicFormat.Cbt,
            ".pdf" => ComicFormat.Pdf,
            _ => ComicFormat.Unknown,
        };
    }
}
