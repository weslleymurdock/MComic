using System.Buffers.Binary;
using MComic.Reader.Exceptions;
using MComic.Reader.Models;

namespace MComic.Reader.Imaging;

/// <summary>
/// Zero-dependency binary image header inspector supporting JPEG, PNG, and WebP without decoding full pixel buffers.
/// </summary>
public sealed class ImageMetadataInspector : IImageMetadataInspector
{
    /// <summary>
    /// Maximum number of JPEG marker segments inspected before rejecting a malformed file.
    /// </summary>
    private const int MaxJpegMarkers = 4_096;

    /// <summary>
    /// Maximum allowed pixel dimension for a single axis to reject corrupted header dimensions.
    /// </summary>
    private const int MaxReasonableDimension = 65_535;

    /// <summary>
    /// Standard 8-byte PNG file signature.
    /// </summary>
    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <inheritdoc />
    public bool IsSupportedImageExtension(string? fileNameOrPath)
    {
        return InferFormatFromExtension(fileNameOrPath) is not ComicImageFormat.Unknown;
    }

    /// <inheritdoc />
    public ComicImageFormat InferFormatFromExtension(string? fileNameOrPath)
    {
        if (string.IsNullOrWhiteSpace(fileNameOrPath))
        {
            return ComicImageFormat.Unknown;
        }

        var extension = Path.GetExtension(fileNameOrPath.Trim());
        if (string.IsNullOrEmpty(extension))
        {
            return ComicImageFormat.Unknown;
        }

        return extension.ToLowerInvariant() switch
        {
            ".jpg" or ".jpeg" => ComicImageFormat.Jpeg,
            ".png" => ComicImageFormat.Png,
            ".webp" => ComicImageFormat.WebP,
            _ => ComicImageFormat.Unknown,
        };
    }

    /// <inheritdoc />
    public async Task<ImageMetadata> InspectAsync(
        Stream stream,
        long? knownSizeBytes,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stream);
        cancellationToken.ThrowIfCancellationRequested();

        if (!stream.CanRead)
        {
            throw new InvalidComicImageException("Image stream must be readable.");
        }

        var originalPosition = stream.CanSeek ? stream.Position : 0L;
        var resolvedSize = knownSizeBytes ?? (stream.CanSeek ? stream.Length - originalPosition : null);

        if (resolvedSize is <= 0)
        {
            throw new InvalidComicImageException("Image resource is empty.");
        }

        try
        {
            var header = new byte[12];
            var bytesRead = await ReadUpToAsync(stream, header, cancellationToken).ConfigureAwait(false);
            if (bytesRead == 0)
            {
                throw new InvalidComicImageException("Image resource is empty.");
            }

            if (bytesRead >= 8 && header.AsSpan(0, 8).SequenceEqual(PngSignature))
            {
                return await InspectPngAsync(stream, header, bytesRead, resolvedSize, cancellationToken)
                    .ConfigureAwait(false);
            }

            if (bytesRead >= 2 && header[0] == 0xFF && header[1] == 0xD8)
            {
                return await InspectJpegAsync(stream, header, bytesRead, resolvedSize, cancellationToken)
                    .ConfigureAwait(false);
            }

            if (bytesRead >= 12 &&
                header[0] == (byte)'R' && header[1] == (byte)'I' && header[2] == (byte)'F' && header[3] == (byte)'F' &&
                header[8] == (byte)'W' && header[9] == (byte)'E' && header[10] == (byte)'B' && header[11] == (byte)'P')
            {
                return await InspectWebPAsync(stream, resolvedSize, cancellationToken).ConfigureAwait(false);
            }

            throw new InvalidComicImageException(
                "Unsupported or invalid image header. Supported binary image formats are JPEG, PNG, and WebP.");
        }
        finally
        {
            if (stream.CanSeek)
            {
                stream.Position = originalPosition;
            }
        }
    }

    /// <summary>
    /// Parses the PNG IHDR chunk following the 8-byte PNG signature to validate and extract dimensions.
    /// </summary>
    /// <param name="stream">The image stream.</param>
    /// <param name="initialBuffer">The initial bytes already read from the stream.</param>
    /// <param name="initialBytesRead">The number of valid bytes in <paramref name="initialBuffer"/>.</param>
    /// <param name="sizeBytes">The optional total resource size in bytes.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>The validated PNG <see cref="ImageMetadata"/>.</returns>
    private static async Task<ImageMetadata> InspectPngAsync(
        Stream stream,
        byte[] initialBuffer,
        int initialBytesRead,
        long? sizeBytes,
        CancellationToken cancellationToken)
    {
        const int requiredTotalBytes = 24;
        var ihdrBuffer = new byte[requiredTotalBytes];
        Buffer.BlockCopy(initialBuffer, 0, ihdrBuffer, 0, initialBytesRead);

        if (initialBytesRead < requiredTotalBytes)
        {
            var remaining = requiredTotalBytes - initialBytesRead;
            var read = await ReadUpToAsync(stream, ihdrBuffer.AsMemory(initialBytesRead, remaining), cancellationToken)
                .ConfigureAwait(false);

            if (read < remaining)
            {
                throw new InvalidComicImageException("PNG image header is truncated.");
            }
        }

        var chunkLength = BinaryPrimitives.ReadUInt32BigEndian(ihdrBuffer.AsSpan(8, 4));
        if (chunkLength != 13 ||
            ihdrBuffer[12] != (byte)'I' ||
            ihdrBuffer[13] != (byte)'H' ||
            ihdrBuffer[14] != (byte)'D' ||
            ihdrBuffer[15] != (byte)'R')
        {
            throw new InvalidComicImageException("PNG image does not start with a valid IHDR chunk.");
        }

        var width = BinaryPrimitives.ReadUInt32BigEndian(ihdrBuffer.AsSpan(16, 4));
        var height = BinaryPrimitives.ReadUInt32BigEndian(ihdrBuffer.AsSpan(20, 4));

        return CreateValidatedMetadata(ComicImageFormat.Png, width, height, sizeBytes);
    }

    /// <summary>
    /// Walks JPEG marker segments until a Start-Of-Frame (SOF) marker is reached to extract image dimensions.
    /// </summary>
    /// <param name="stream">The image stream.</param>
    /// <param name="initialBuffer">The initial bytes already read from the stream.</param>
    /// <param name="initialBytesRead">The number of valid bytes in <paramref name="initialBuffer"/>.</param>
    /// <param name="sizeBytes">The optional total resource size in bytes.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>The validated JPEG <see cref="ImageMetadata"/>.</returns>
    private static async Task<ImageMetadata> InspectJpegAsync(
        Stream stream,
        byte[] initialBuffer,
        int initialBytesRead,
        long? sizeBytes,
        CancellationToken cancellationToken)
    {
        var reader = new PrefixedStreamReader(stream, initialBuffer, offset: 2, count: initialBytesRead - 2);
        var markerCount = 0;

        while (markerCount++ < MaxJpegMarkers)
        {
            var prefix = await reader.ReadByteOrEofAsync(cancellationToken).ConfigureAwait(false);
            if (prefix < 0)
            {
                throw new InvalidComicImageException("JPEG image is truncated before reaching a Start-Of-Frame marker.");
            }

            if (prefix != 0xFF)
            {
                throw new InvalidComicImageException("JPEG image contains an invalid marker structure.");
            }

            int marker;
            do
            {
                marker = await reader.ReadByteOrEofAsync(cancellationToken).ConfigureAwait(false);
                if (marker < 0)
                {
                    throw new InvalidComicImageException("JPEG image is truncated inside a marker header.");
                }
            }
            while (marker == 0xFF);

            if (marker == 0x00)
            {
                throw new InvalidComicImageException("JPEG image contains an unexpected stuffed byte before frame header.");
            }

            // Standalone markers without a length payload.
            if (marker == 0xD8 || marker == 0x01 || (marker >= 0xD0 && marker <= 0xD7))
            {
                continue;
            }

            // End of image (EOI) or Start of Scan (SOS) reached before any SOF frame header.
            if (marker is 0xD9 or 0xDA)
            {
                throw new InvalidComicImageException("JPEG image ended before a valid Start-Of-Frame marker was found.");
            }

            var lengthBytes = new byte[2];
            await reader.ReadExactlyAsync(lengthBytes, "JPEG segment length is truncated.", cancellationToken)
                .ConfigureAwait(false);

            var segmentLength = BinaryPrimitives.ReadUInt16BigEndian(lengthBytes);
            if (segmentLength < 2)
            {
                throw new InvalidComicImageException("JPEG marker segment declares an invalid length.");
            }

            var payloadLength = segmentLength - 2;
            if (IsStartOfFrameMarker(marker))
            {
                if (payloadLength < 5)
                {
                    throw new InvalidComicImageException("JPEG Start-Of-Frame segment is too short to contain dimensions.");
                }

                var sofHeader = new byte[5];
                await reader.ReadExactlyAsync(sofHeader, "JPEG Start-Of-Frame header is truncated.", cancellationToken)
                    .ConfigureAwait(false);

                var height = BinaryPrimitives.ReadUInt16BigEndian(sofHeader.AsSpan(1, 2));
                var width = BinaryPrimitives.ReadUInt16BigEndian(sofHeader.AsSpan(3, 2));

                return CreateValidatedMetadata(ComicImageFormat.Jpeg, width, height, sizeBytes);
            }

            await reader.SkipExactlyAsync(payloadLength, "JPEG marker segment payload is truncated.", cancellationToken)
                .ConfigureAwait(false);
        }

        throw new InvalidComicImageException("JPEG image exceeded the maximum number of inspected markers.");
    }

    /// <summary>
    /// Parses the primary WebP chunk header (<c>VP8 </c>, <c>VP8L</c>, or <c>VP8X</c>) to extract dimensions.
    /// </summary>
    /// <param name="stream">The image stream positioned immediately after the 12-byte RIFF/WEBP header.</param>
    /// <param name="sizeBytes">The optional total resource size in bytes.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>The validated WebP <see cref="ImageMetadata"/>.</returns>
    private static async Task<ImageMetadata> InspectWebPAsync(
        Stream stream,
        long? sizeBytes,
        CancellationToken cancellationToken)
    {
        var chunkHeader = new byte[8];
        if (await ReadUpToAsync(stream, chunkHeader, cancellationToken).ConfigureAwait(false) < 8)
        {
            throw new InvalidComicImageException("WebP image header is truncated.");
        }

        var chunkId = chunkHeader.AsSpan(0, 4);
        var chunkSize = BinaryPrimitives.ReadUInt32LittleEndian(chunkHeader.AsSpan(4, 4));

        // Lossy VP8 chunk.
        if (chunkId[0] == (byte)'V' && chunkId[1] == (byte)'P' && chunkId[2] == (byte)'8' && chunkId[3] == (byte)' ')
        {
            if (chunkSize < 10)
            {
                throw new InvalidComicImageException("WebP VP8 chunk is too short.");
            }

            var vp8Header = new byte[10];
            if (await ReadUpToAsync(stream, vp8Header, cancellationToken).ConfigureAwait(false) < 10)
            {
                throw new InvalidComicImageException("WebP VP8 frame header is truncated.");
            }

            if (vp8Header[3] != 0x9D || vp8Header[4] != 0x01 || vp8Header[5] != 0x2A)
            {
                throw new InvalidComicImageException("WebP VP8 frame start code is invalid.");
            }

            var width = (uint)(BinaryPrimitives.ReadUInt16LittleEndian(vp8Header.AsSpan(6, 2)) & 0x3FFF);
            var height = (uint)(BinaryPrimitives.ReadUInt16LittleEndian(vp8Header.AsSpan(8, 2)) & 0x3FFF);
            return CreateValidatedMetadata(ComicImageFormat.WebP, width, height, sizeBytes);
        }

        // Lossless VP8L chunk.
        if (chunkId[0] == (byte)'V' && chunkId[1] == (byte)'P' && chunkId[2] == (byte)'8' && chunkId[3] == (byte)'L')
        {
            if (chunkSize < 5)
            {
                throw new InvalidComicImageException("WebP VP8L chunk is too short.");
            }

            var vp8lHeader = new byte[5];
            if (await ReadUpToAsync(stream, vp8lHeader, cancellationToken).ConfigureAwait(false) < 5)
            {
                throw new InvalidComicImageException("WebP VP8L header is truncated.");
            }

            if (vp8lHeader[0] != 0x2F)
            {
                throw new InvalidComicImageException("WebP VP8L signature byte is invalid.");
            }

            var bits = BinaryPrimitives.ReadUInt32LittleEndian(vp8lHeader.AsSpan(1, 4));
            var width = (bits & 0x3FFF) + 1;
            var height = ((bits >> 14) & 0x3FFF) + 1;
            return CreateValidatedMetadata(ComicImageFormat.WebP, width, height, sizeBytes);
        }

        // Extended VP8X chunk.
        if (chunkId[0] == (byte)'V' && chunkId[1] == (byte)'P' && chunkId[2] == (byte)'8' && chunkId[3] == (byte)'X')
        {
            if (chunkSize < 10)
            {
                throw new InvalidComicImageException("WebP VP8X chunk is too short.");
            }

            var vp8xHeader = new byte[10];
            if (await ReadUpToAsync(stream, vp8xHeader, cancellationToken).ConfigureAwait(false) < 10)
            {
                throw new InvalidComicImageException("WebP VP8X header is truncated.");
            }

            var width = (uint)(vp8xHeader[4] | (vp8xHeader[5] << 8) | (vp8xHeader[6] << 16)) + 1;
            var height = (uint)(vp8xHeader[7] | (vp8xHeader[8] << 8) | (vp8xHeader[9] << 16)) + 1;
            return CreateValidatedMetadata(ComicImageFormat.WebP, width, height, sizeBytes);
        }

        throw new InvalidComicImageException("WebP image contains an unsupported or invalid primary chunk.");
    }

    /// <summary>
    /// Determines whether a JPEG marker byte identifies a Start-Of-Frame segment containing image dimensions.
    /// </summary>
    /// <param name="marker">The marker byte following <c>0xFF</c>.</param>
    /// <returns><see langword="true"/> if the marker is a Start-Of-Frame marker; otherwise, <see langword="false"/>.</returns>
    private static bool IsStartOfFrameMarker(int marker)
    {
        return marker is >= 0xC0 and <= 0xCF and not 0xC4 and not 0xC8 and not 0xCC;
    }

    /// <summary>
    /// Validates extracted pixel dimensions and constructs an <see cref="ImageMetadata"/> record.
    /// </summary>
    /// <param name="format">The detected image format.</param>
    /// <param name="width">The extracted width in pixels.</param>
    /// <param name="height">The extracted height in pixels.</param>
    /// <param name="sizeBytes">The optional resource size in bytes.</param>
    /// <returns>A validated <see cref="ImageMetadata"/> instance.</returns>
    private static ImageMetadata CreateValidatedMetadata(
        ComicImageFormat format,
        uint width,
        uint height,
        long? sizeBytes)
    {
        if (width == 0 || height == 0 || width > MaxReasonableDimension || height > MaxReasonableDimension)
        {
            throw new InvalidComicImageException(
                $"Image declares invalid dimensions ({width}x{height}).");
        }

        return new ImageMetadata(format, (int)width, (int)height, sizeBytes);
    }

    /// <summary>
    /// Reads up to <paramref name="buffer"/> length bytes from a stream, handling partial reads cleanly.
    /// </summary>
    /// <param name="stream">The readable stream.</param>
    /// <param name="buffer">The destination memory buffer.</param>
    /// <param name="cancellationToken">The token used to cancel the read.</param>
    /// <returns>The total number of bytes read (may be less than buffer length on EOF).</returns>
    private static async Task<int> ReadUpToAsync(
        Stream stream,
        Memory<byte> buffer,
        CancellationToken cancellationToken)
    {
        var totalRead = 0;
        while (totalRead < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer[totalRead..], cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                break;
            }

            totalRead += read;
        }

        return totalRead;
    }

    /// <summary>
    /// Reads sequentially from a pre-buffered prefix array before continuing from the underlying stream.
    /// </summary>
    /// <param name="stream">The underlying readable stream.</param>
    /// <param name="prefix">The buffer containing already-read prefix bytes.</param>
    /// <param name="offset">The starting offset within <paramref name="prefix"/>.</param>
    /// <param name="count">The number of unread bytes remaining in <paramref name="prefix"/>.</param>
    private sealed class PrefixedStreamReader(Stream stream, byte[] prefix, int offset, int count)
    {
        /// <summary>
        /// Current cursor position within the prefix buffer.
        /// </summary>
        private int _prefixOffset = offset;

        /// <summary>
        /// Remaining unread byte count in the prefix buffer.
        /// </summary>
        private int _prefixRemaining = count;

        /// <summary>
        /// Single-byte scratch buffer used for async single-byte reads.
        /// </summary>
        private readonly byte[] _singleByte = new byte[1];

        /// <summary>
        /// Reads the next byte or returns <c>-1</c> on end of stream.
        /// </summary>
        /// <param name="cancellationToken">The token used to cancel the read.</param>
        /// <returns>The byte value (<c>0..255</c>), or <c>-1</c> if EOF was reached.</returns>
        public async Task<int> ReadByteOrEofAsync(CancellationToken cancellationToken)
        {
            if (_prefixRemaining > 0)
            {
                _prefixRemaining--;
                return prefix[_prefixOffset++];
            }

            var read = await stream.ReadAsync(_singleByte.AsMemory(), cancellationToken).ConfigureAwait(false);
            return read == 0 ? -1 : _singleByte[0];
        }

        /// <summary>
        /// Reads the exact number of bytes required to fill <paramref name="destination"/>, or throws on premature EOF.
        /// </summary>
        /// <param name="destination">The destination buffer.</param>
        /// <param name="truncationMessage">The error message used when EOF is reached early.</param>
        /// <param name="cancellationToken">The token used to cancel the read.</param>
        public async Task ReadExactlyAsync(
            Memory<byte> destination,
            string truncationMessage,
            CancellationToken cancellationToken)
        {
            var copied = 0;
            if (_prefixRemaining > 0)
            {
                var fromPrefix = Math.Min(_prefixRemaining, destination.Length);
                prefix.AsMemory(_prefixOffset, fromPrefix).CopyTo(destination);
                _prefixOffset += fromPrefix;
                _prefixRemaining -= fromPrefix;
                copied += fromPrefix;
            }

            while (copied < destination.Length)
            {
                var read = await stream.ReadAsync(destination[copied..], cancellationToken).ConfigureAwait(false);
                if (read == 0)
                {
                    throw new InvalidComicImageException(truncationMessage);
                }

                copied += read;
            }
        }

        /// <summary>
        /// Advances past exactly <paramref name="byteCount"/> bytes, throwing on premature EOF.
        /// </summary>
        /// <param name="byteCount">The number of bytes to skip.</param>
        /// <param name="truncationMessage">The error message used when EOF is reached early.</param>
        /// <param name="cancellationToken">The token used to cancel the operation.</param>
        public async Task SkipExactlyAsync(
            int byteCount,
            string truncationMessage,
            CancellationToken cancellationToken)
        {
            var remaining = byteCount;
            if (_prefixRemaining > 0)
            {
                var fromPrefix = Math.Min(_prefixRemaining, remaining);
                _prefixOffset += fromPrefix;
                _prefixRemaining -= fromPrefix;
                remaining -= fromPrefix;
            }

            if (remaining == 0)
            {
                return;
            }

            if (stream.CanSeek)
            {
                var targetPosition = stream.Position + remaining;
                if (targetPosition > stream.Length)
                {
                    throw new InvalidComicImageException(truncationMessage);
                }

                stream.Position = targetPosition;
                return;
            }

            var discardBuffer = new byte[Math.Min(remaining, 4096)];
            while (remaining > 0)
            {
                var toRead = Math.Min(remaining, discardBuffer.Length);
                var read = await stream.ReadAsync(discardBuffer.AsMemory(0, toRead), cancellationToken)
                    .ConfigureAwait(false);
                if (read == 0)
                {
                    throw new InvalidComicImageException(truncationMessage);
                }

                remaining -= read;
            }
        }
    }
}
