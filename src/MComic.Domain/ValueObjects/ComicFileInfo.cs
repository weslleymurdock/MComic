using MComic.Domain.Enums;
using MComic.Domain.Exceptions;

namespace MComic.Domain.ValueObjects;

/// <summary>
/// Represents original file information for a comic book.
/// </summary>
/// <param name="FileName">The original file or folder name of the comic content, without path traversal segments.</param>
/// <param name="Format">The supported comic format.</param>
/// <param name="FileSizeBytes">The optional total file size in bytes.</param>
/// <param name="ContentType">The optional MIME content type.</param>
/// <param name="Checksum">The optional integrity checksum provided by the source or local storage.</param>
public sealed record ComicFileInfo(
    string FileName,
    ComicFormat Format,
    long? FileSizeBytes = null,
    string? ContentType = null,
    string? Checksum = null)
{
    /// <summary>
    /// Gets the validated original file or folder name.
    /// </summary>
    public string FileName { get; } = ValidateFileName(FileName);

    /// <summary>
    /// Gets the validated comic format.
    /// </summary>
    public ComicFormat Format { get; } = ComicFormatResolver.EnsureSupported(Format, nameof(Format));

    /// <summary>
    /// Gets the optional file size in bytes.
    /// </summary>
    public long? FileSizeBytes { get; } = ValidateFileSize(FileSizeBytes);

    /// <summary>
    /// Gets the optional MIME content type.
    /// </summary>
    public string? ContentType { get; } = NormalizeOptionalText(ContentType);

    /// <summary>
    /// Gets the optional integrity checksum.
    /// </summary>
    public string? Checksum { get; } = NormalizeOptionalText(Checksum);

    /// <summary>
    /// Validates that the file name is non-empty and does not contain path traversal or directory separator characters.
    /// </summary>
    /// <param name="fileName">The file name to validate.</param>
    /// <returns>The trimmed, validated file name.</returns>
    /// <exception cref="DomainValidationException">Thrown when <paramref name="fileName"/> is invalid or unsafe.</exception>
    private static string ValidateFileName(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            throw new DomainValidationException(
                "Comic file name cannot be null, empty, or whitespace.",
                nameof(FileName));
        }

        var trimmed = fileName.Trim();
        if (trimmed.Contains("..", StringComparison.Ordinal) ||
            trimmed.Contains('/') ||
            trimmed.Contains('\\'))
        {
            throw new DomainValidationException(
                "Comic file name cannot contain path separators or traversal segments.",
                nameof(FileName));
        }

        return trimmed;
    }

    /// <summary>
    /// Validates that the file size, when provided, is non-negative.
    /// </summary>
    /// <param name="fileSizeBytes">The file size in bytes to validate.</param>
    /// <returns>The validated file size.</returns>
    /// <exception cref="DomainValidationException">Thrown when <paramref name="fileSizeBytes"/> is negative.</exception>
    private static long? ValidateFileSize(long? fileSizeBytes)
    {
        if (fileSizeBytes is < 0)
        {
            throw new DomainValidationException(
                "File size cannot be negative.",
                nameof(FileSizeBytes));
        }

        return fileSizeBytes;
    }

    /// <summary>
    /// Trims optional text and converts whitespace-only strings to <see langword="null"/>.
    /// </summary>
    /// <param name="value">The optional text value to normalize.</param>
    /// <returns>The normalized string, or <see langword="null"/>.</returns>
    private static string? NormalizeOptionalText(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
