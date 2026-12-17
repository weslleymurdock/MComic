using System.Buffers.Binary;
using System.IO.Compression;
using MComic.Application.Abstractions.Common;
using MComic.Application.Abstractions.Storage;
using MComic.Application.DependencyInjection;
using MComic.Infrastructure.DependencyInjection;
using MComic.Reader.DependencyInjection;
using MComic.Reader.Models;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace MComic.Reader.Tests.TestHelpers;

/// <summary>
/// Provides deterministic binary image fixtures, CBZ/<c>.mcomic</c> archive builders, and isolated storage scopes
/// for reader engine unit and integration tests.
/// </summary>
internal static class ReaderTestFixtures
{
    /// <summary>
    /// Creates a minimal, header-valid PNG image byte array with the specified pixel dimensions.
    /// </summary>
    /// <param name="width">The PNG width in pixels.</param>
    /// <param name="height">The PNG height in pixels.</param>
    /// <returns>A byte array containing a valid PNG header and IHDR chunk.</returns>
    public static byte[] CreateValidPngBytes(int width, int height)
    {
        var bytes = new byte[33];
        // PNG signature
        byte[] signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        Buffer.BlockCopy(signature, 0, bytes, 0, signature.Length);

        // IHDR length (13)
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(8, 4), 13);
        bytes[12] = (byte)'I';
        bytes[13] = (byte)'H';
        bytes[14] = (byte)'D';
        bytes[15] = (byte)'R';
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(16, 4), (uint)width);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(20, 4), (uint)height);
        bytes[24] = 8; // bit depth
        bytes[25] = 2; // color type RGB
        return bytes;
    }

    /// <summary>
    /// Creates a minimal, header-valid JPEG image byte array with an APP0 segment and SOF0 frame header.
    /// </summary>
    /// <param name="width">The JPEG width in pixels.</param>
    /// <param name="height">The JPEG height in pixels.</param>
    /// <returns>A byte array containing valid JPEG SOI, APP0, SOF0, and EOI markers.</returns>
    public static byte[] CreateValidJpegBytes(int width, int height)
    {
        using var stream = new MemoryStream();
        // SOI
        stream.Write([0xFF, 0xD8]);
        // APP0 segment (length = 6, payload = 4 bytes)
        stream.Write([0xFF, 0xE0, 0x00, 0x06, 0x4A, 0x46, 0x49, 0x46]);
        // SOF0 segment (length = 11: 2 len + 1 precision + 2 height + 2 width + 1 components + 3 comp info)
        stream.Write([0xFF, 0xC0, 0x00, 0x0B, 0x08]);
        var dims = new byte[4];
        BinaryPrimitives.WriteUInt16BigEndian(dims.AsSpan(0, 2), (ushort)height);
        BinaryPrimitives.WriteUInt16BigEndian(dims.AsSpan(2, 2), (ushort)width);
        stream.Write(dims);
        stream.Write([0x01, 0x01, 0x11, 0x00]);
        // EOI
        stream.Write([0xFF, 0xD9]);
        return stream.ToArray();
    }

    /// <summary>
    /// Creates a minimal, header-valid lossless WebP (VP8L) image byte array with the specified pixel dimensions.
    /// </summary>
    /// <param name="width">The WebP width in pixels.</param>
    /// <param name="height">The WebP height in pixels.</param>
    /// <returns>A byte array containing valid RIFF/WEBP and VP8L headers.</returns>
    public static byte[] CreateValidWebPBytes(int width, int height)
    {
        var bytes = new byte[25];
        bytes[0] = (byte)'R';
        bytes[1] = (byte)'I';
        bytes[2] = (byte)'F';
        bytes[3] = (byte)'F';
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4, 4), 17);
        bytes[8] = (byte)'W';
        bytes[9] = (byte)'E';
        bytes[10] = (byte)'B';
        bytes[11] = (byte)'P';
        bytes[12] = (byte)'V';
        bytes[13] = (byte)'P';
        bytes[14] = (byte)'8';
        bytes[15] = (byte)'L';
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(16, 4), 5);
        bytes[20] = 0x2F;
        var packed = ((uint)(width - 1) & 0x3FFF) | (((uint)(height - 1) & 0x3FFF) << 14);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(21, 4), packed);
        return bytes;
    }

    /// <summary>
    /// Writes a ZIP/CBZ archive containing the specified entries to disk.
    /// </summary>
    /// <param name="filePath">The destination archive file path.</param>
    /// <param name="entries">The sequence of entry name and raw payload byte pairs.</param>
    public static void CreateZipFile(string filePath, IEnumerable<(string EntryName, byte[] Content)> entries)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
        using var fileStream = new FileStream(filePath, FileMode.Create, FileAccess.Write, FileShare.None);
        using var archive = new ZipArchive(fileStream, ZipArchiveMode.Create, leaveOpen: false);

        foreach (var (entryName, content) in entries)
        {
            var entry = archive.CreateEntry(entryName, CompressionLevel.NoCompression);
            using var entryStream = entry.Open();
            entryStream.Write(content, 0, content.Length);
        }
    }

    /// <summary>
    /// Creates an in-memory ZIP/CBZ archive stream positioned at byte 0.
    /// </summary>
    /// <param name="entries">The sequence of entry name and raw payload byte pairs.</param>
    /// <returns>A seekable <see cref="MemoryStream"/> containing the ZIP archive.</returns>
    public static MemoryStream CreateZipStream(IEnumerable<(string EntryName, byte[] Content)> entries)
    {
        var memory = new MemoryStream();
        using (var archive = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (entryName, content) in entries)
            {
                var entry = archive.CreateEntry(entryName, CompressionLevel.NoCompression);
                using var entryStream = entry.Open();
                entryStream.Write(content, 0, content.Length);
            }
        }

        memory.Position = 0;
        return memory;
    }
}

/// <summary>
/// Isolated temporary storage directory scope wiring Application, Infrastructure, and Reader services
/// for deterministic integration tests.
/// </summary>
internal sealed class ReaderTempTestScope : IApplicationStoragePaths, IDisposable
{
    /// <summary>
    /// Initializes a new isolated temporary root directory for this test scope.
    /// </summary>
    public ReaderTempTestScope()
    {
        RootDirectory = Path.Combine(
            Path.GetTempPath(),
            "MComic.Reader.Tests",
            Guid.NewGuid().ToString("N"));

        AppDataDirectory = Path.Combine(RootDirectory, "AppData");
        CacheDirectory = Path.Combine(RootDirectory, "Cache");
        WorkspaceDirectory = Path.Combine(RootDirectory, "Workspace");

        Directory.CreateDirectory(AppDataDirectory);
        Directory.CreateDirectory(CacheDirectory);
        Directory.CreateDirectory(WorkspaceDirectory);
    }

    /// <summary>
    /// Gets the root temporary directory for this scope.
    /// </summary>
    public string RootDirectory { get; }

    /// <summary>
    /// Gets a scratch directory for placing test CBZ files and local image folders.
    /// </summary>
    public string WorkspaceDirectory { get; }

    /// <inheritdoc />
    public string AppDataDirectory { get; }

    /// <inheritdoc />
    public string CacheDirectory { get; }

    /// <summary>
    /// Builds a scope-validated <see cref="ServiceProvider"/> with Application, Infrastructure, and Reader registrations.
    /// </summary>
    /// <param name="clock">An optional deterministic clock override.</param>
    /// <param name="configureReader">An optional delegate to configure <see cref="ReaderOptions"/>.</param>
    /// <param name="configureServices">An optional delegate for additional test service overrides.</param>
    /// <returns>A configured <see cref="ServiceProvider"/>.</returns>
    public ServiceProvider BuildServiceProvider(
        IDateTimeProvider? clock = null,
        Action<ReaderOptions>? configureReader = null,
        Action<IServiceCollection>? configureServices = null)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IApplicationStoragePaths>(this);

        if (clock is not null)
        {
            services.AddSingleton(clock);
        }

        services.AddMComicApplication();
        services.AddMComicLocalPersistence(configureSqlite: sqlite =>
        {
            sqlite.EnableConnectionPooling = false;
        });
        services.AddMComicReader(configureReader);

        configureServices?.Invoke(services);
        return services.BuildServiceProvider(validateScopes: true);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        SqliteConnection.ClearAllPools();

        try
        {
            if (Directory.Exists(RootDirectory))
            {
                Directory.Delete(RootDirectory, recursive: true);
            }
        }
        catch (IOException)
        {
            // Best-effort cleanup on Windows.
        }
    }
}

/// <summary>
/// Controllable <see cref="IDateTimeProvider"/> test double for deterministic timestamp and debounce tests.
/// </summary>
/// <param name="initialUtcNow">The initial UTC timestamp.</param>
internal sealed class FakeDateTimeProvider(DateTimeOffset initialUtcNow) : IDateTimeProvider
{
    /// <summary>
    /// Gets or sets the current UTC timestamp returned by <see cref="UtcNow"/>.
    /// </summary>
    public DateTimeOffset CurrentUtcNow { get; set; } = initialUtcNow;

    /// <inheritdoc />
    public DateTimeOffset UtcNow => CurrentUtcNow;
}
