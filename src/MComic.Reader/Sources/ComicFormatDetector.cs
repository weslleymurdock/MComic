using MComic.Domain.Enums;

namespace MComic.Reader.Sources;

/// <summary>
/// Inspects binary file signatures to detect ZIP/CBZ, RAR4/RAR5/CBR, and PDF comic containers reliably.
/// </summary>
public sealed class ComicFormatDetector : IComicFormatDetector
{
    /// <summary>
    /// Maximum number of leading header bytes needed to classify all supported binary container signatures.
    /// </summary>
    private const int HeaderProbeLength = 8;

    /// <inheritdoc />
    public async Task<ComicFormat> DetectAsync(
        Stream stream,
        ComicFormat declaredFormat = ComicFormat.Unknown,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        cancellationToken.ThrowIfCancellationRequested();

        if (!stream.CanSeek)
        {
            return ComicFormat.Unknown;
        }

        var originalPosition = stream.Position;
        try
        {
            stream.Position = 0;
            var header = new byte[HeaderProbeLength];
            var totalRead = 0;

            while (totalRead < header.Length)
            {
                var read = await stream.ReadAsync(header.AsMemory(totalRead), cancellationToken)
                    .ConfigureAwait(false);
                if (read == 0)
                {
                    break;
                }

                totalRead += read;
            }

            return DetectFromHeader(header.AsSpan(0, totalRead));
        }
        finally
        {
            stream.Position = originalPosition;
        }
    }

    /// <summary>
    /// Identifies a supported comic format from its leading binary signature bytes.
    /// </summary>
    /// <param name="header">The leading bytes read from the start of the stream.</param>
    /// <returns>The detected <see cref="ComicFormat"/>, or <see cref="ComicFormat.Unknown"/>.</returns>
    internal static ComicFormat DetectFromHeader(ReadOnlySpan<byte> header)
    {
        // ZIP / CBZ / .mcomic: PK\x03\x04 (local file header) or PK\x05\x06 (empty archive EOCD)
        if (header.Length >= 4 &&
            header[0] == 0x50 &&
            header[1] == 0x4B &&
            ((header[2] == 0x03 && header[3] == 0x04) || (header[2] == 0x05 && header[3] == 0x06)))
        {
            return ComicFormat.Cbz;
        }

        // RAR4: Rar!\x1A\x07\x00
        if (header.Length >= 7 &&
            header[0] == 0x52 &&
            header[1] == 0x61 &&
            header[2] == 0x72 &&
            header[3] == 0x21 &&
            header[4] == 0x1A &&
            header[5] == 0x07 &&
            header[6] == 0x00)
        {
            return ComicFormat.Cbr;
        }

        // RAR5: Rar!\x1A\x07\x01\x00
        if (header.Length >= 8 &&
            header[0] == 0x52 &&
            header[1] == 0x61 &&
            header[2] == 0x72 &&
            header[3] == 0x21 &&
            header[4] == 0x1A &&
            header[5] == 0x07 &&
            header[6] == 0x01 &&
            header[7] == 0x00)
        {
            return ComicFormat.Cbr;
        }

        // PDF: %PDF-
        if (header.Length >= 5 &&
            header[0] == 0x25 &&
            header[1] == 0x50 &&
            header[2] == 0x44 &&
            header[3] == 0x46 &&
            header[4] == 0x2D)
        {
            return ComicFormat.Pdf;
        }

        return ComicFormat.Unknown;
    }
}
