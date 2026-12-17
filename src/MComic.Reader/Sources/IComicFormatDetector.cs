using MComic.Domain.Enums;

namespace MComic.Reader.Sources;

/// <summary>
/// Detects a comic container format by inspecting binary file signatures rather than relying on file extensions alone.
/// </summary>
public interface IComicFormatDetector
{
    /// <summary>
    /// Inspects the leading bytes of a seekable stream to determine its actual <see cref="ComicFormat"/>.
    /// </summary>
    /// <param name="stream">The readable, seekable stream to inspect. Its position is restored before returning.</param>
    /// <param name="declaredFormat">An optional declared format from metadata used only for contextual validation.</param>
    /// <param name="cancellationToken">The token used to cancel the read.</param>
    /// <returns>
    /// The detected <see cref="ComicFormat"/> (<see cref="ComicFormat.Cbz"/>, <see cref="ComicFormat.Cbr"/>,
    /// or <see cref="ComicFormat.Pdf"/>), or <see cref="ComicFormat.Unknown"/> when no supported binary signature matches.
    /// </returns>
    Task<ComicFormat> DetectAsync(
        Stream stream,
        ComicFormat declaredFormat = ComicFormat.Unknown,
        CancellationToken cancellationToken = default);
}
