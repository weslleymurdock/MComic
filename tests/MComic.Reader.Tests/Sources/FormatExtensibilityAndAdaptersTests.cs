using System.Buffers.Binary;
using System.Text;
using MComic.Application.Abstractions.Common;
using MComic.Application.Abstractions.Persistence;
using MComic.Application.Abstractions.Providers;
using MComic.Application.Abstractions.Storage;
using MComic.Application.Contracts;
using MComic.Application.DependencyInjection;
using MComic.Application.Exceptions;
using MComic.Application.Services;
using MComic.Domain.Entities;
using MComic.Domain.Enums;
using MComic.Domain.ValueObjects;
using MComic.Reader.Caching;
using MComic.Reader.DependencyInjection;
using MComic.Reader.Exceptions;
using MComic.Reader.Imaging;
using MComic.Reader.Models;
using MComic.Reader.Ordering;
using MComic.Reader.Sessions;
using MComic.Reader.Sources;
using MComic.Reader.Tests.TestHelpers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Xunit;

namespace MComic.Reader.Tests.Sources;

/// <summary>
/// Validates Stage 7 binary format detection, CBR (RAR) archive reading, PDF on-demand rendering,
/// graceful unsupported/corrupt handling, and provider-independent cross-provider reading.
/// </summary>
public sealed class FormatExtensibilityAndAdaptersTests : IDisposable
{
    /// <summary>
    /// Temporary isolated directory for test fixtures and cache files.
    /// </summary>
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), $"mcomic-stage7-reader-{Guid.NewGuid():N}");

    /// <summary>
    /// Initializes a new instance of <see cref="FormatExtensibilityAndAdaptersTests"/>.
    /// </summary>
    public FormatExtensibilityAndAdaptersTests()
    {
        Directory.CreateDirectory(_tempRoot);
    }

    /// <summary>
    /// Verifies that <see cref="ComicFormatDetector"/> detects ZIP/CBZ, RAR4/RAR5/CBR, PDF,
    /// and unknown binary signatures while restoring stream position.
    /// </summary>
    [Fact]
    public async Task FormatDetector_IdentifiesBinarySignaturesAndRestoresPosition()
    {
        var ct = TestContext.Current.CancellationToken;
        var detector = new ComicFormatDetector();

        await using var zipStream = new MemoryStream([0x50, 0x4B, 0x03, 0x04, 0x00, 0x00, 0x00, 0x00]);
        zipStream.Position = 3;
        Assert.Equal(ComicFormat.Cbz, await detector.DetectAsync(zipStream, ComicFormat.Unknown, ct));
        Assert.Equal(3, zipStream.Position);

        await using var rar4Stream = new MemoryStream([0x52, 0x61, 0x72, 0x21, 0x1A, 0x07, 0x00, 0xFF]);
        Assert.Equal(ComicFormat.Cbr, await detector.DetectAsync(rar4Stream, ComicFormat.Unknown, ct));

        await using var rar5Stream = new MemoryStream([0x52, 0x61, 0x72, 0x21, 0x1A, 0x07, 0x01, 0x00]);
        Assert.Equal(ComicFormat.Cbr, await detector.DetectAsync(rar5Stream, ComicFormat.Unknown, ct));

        await using var pdfStream = new MemoryStream(Encoding.ASCII.GetBytes("%PDF-1.4\n%test"));
        Assert.Equal(ComicFormat.Pdf, await detector.DetectAsync(pdfStream, ComicFormat.Unknown, ct));

        await using var unknownStream = new MemoryStream(Encoding.UTF8.GetBytes("not a comic"));
        Assert.Equal(ComicFormat.Unknown, await detector.DetectAsync(unknownStream, ComicFormat.Unknown, ct));
    }

    /// <summary>
    /// Verifies that a valid CBR (RAR4) archive opens via <see cref="IComicReaderService.OpenLocalFileAsync"/>,
    /// orders pages naturally, validates image headers, caches pages, and disposes cleanly.
    /// </summary>
    [Fact]
    public async Task CbrAdapter_OpensValidRar4ArchiveOrdersPagesAndLoadsImages()
    {
        var ct = TestContext.Current.CancellationToken;
        var cbrPath = Path.Combine(_tempRoot, "issue-01.cbr");
        var rarBytes = CreateMinimalRar4Archive(
        [
            ("page10.png", ReaderTestFixtures.CreateValidPngBytes(120, 180)),
            ("page2.png", ReaderTestFixtures.CreateValidPngBytes(100, 160)),
            ("cover.png", ReaderTestFixtures.CreateValidPngBytes(90, 140)),
            ("notes.txt", Encoding.UTF8.GetBytes("ignored metadata")),
        ]);
        await File.WriteAllBytesAsync(cbrPath, rarBytes, ct);

        var service = CreateReaderService();
        await using var session = await service.OpenLocalFileAsync(cbrPath, cancellationToken: ct);

        Assert.Equal(ComicFormat.Cbr, session.GetSessionInfo().Format);
        Assert.Equal(3, session.Pages.Count);
        Assert.Equal("cover.png", session.Pages[0].FileName);
        Assert.Equal("page2.png", session.Pages[1].FileName);
        Assert.Equal("page10.png", session.Pages[2].FileName);
        Assert.Equal("cover.png", session.CoverCandidate?.FileName);

        await using var firstPage = await session.LoadCurrentPageAsync(ct);
        Assert.Equal(ComicImageFormat.Png, firstPage.Metadata.Format);
        Assert.Equal(90, firstPage.Metadata.Width);
        Assert.Equal(140, firstPage.Metadata.Height);

        var navAfterNext = await session.MoveNextAsync(ct);
        Assert.Equal(1, navAfterNext.CurrentPageIndex);
        await using var secondPage = await session.LoadCurrentPageAsync(ct);
        Assert.Equal(100, secondPage.Metadata.Width);
        Assert.Equal(160, secondPage.Metadata.Height);

        await session.CloseAsync(ct);
        await Assert.ThrowsAsync<ReaderSessionClosedException>(() => session.MoveNextAsync(ct));
    }

    /// <summary>
    /// Verifies that CBR archives with path traversal entries, encrypted flags, or corrupt bytes fail safely.
    /// </summary>
    [Fact]
    public async Task CbrAdapter_RejectsTraversalEncryptedAndCorruptArchives()
    {
        var ct = TestContext.Current.CancellationToken;
        var service = CreateReaderService();

        // Path traversal entry
        var traversalPath = Path.Combine(_tempRoot, "traversal.cbr");
        await File.WriteAllBytesAsync(
            traversalPath,
            CreateMinimalRar4Archive([("../evil.png", ReaderTestFixtures.CreateValidPngBytes(10, 10))]),
            ct);
        await Assert.ThrowsAsync<CorruptArchiveException>(() =>
            service.OpenLocalFileAsync(traversalPath, cancellationToken: ct));

        // Encrypted entry flag
        var encryptedPath = Path.Combine(_tempRoot, "encrypted.cbr");
        await File.WriteAllBytesAsync(
            encryptedPath,
            CreateMinimalRar4Archive([("page1.png", ReaderTestFixtures.CreateValidPngBytes(10, 10))], markEncrypted: true),
            ct);
        await Assert.ThrowsAsync<CorruptArchiveException>(() =>
            service.OpenLocalFileAsync(encryptedPath, cancellationToken: ct));

        // Corrupt RAR header
        var corruptPath = Path.Combine(_tempRoot, "corrupt.cbr");
        await File.WriteAllBytesAsync(
            corruptPath,
            [0x52, 0x61, 0x72, 0x21, 0x1A, 0x07, 0x00, 0xDE, 0xAD, 0xBE, 0xEF],
            ct);
        await Assert.ThrowsAsync<CorruptArchiveException>(() =>
            service.OpenLocalFileAsync(corruptPath, cancellationToken: ct));
    }

    /// <summary>
    /// Verifies that a valid multi-page PDF document opens via <see cref="IComicReaderService.OpenLocalFileAsync"/>,
    /// renders pages on demand to valid PNG streams, supports navigation and caching, and releases file locks on disposal.
    /// </summary>
    [Fact]
    public async Task PdfAdapter_OpensValidPdfRendersPagesOnDemandAndDisposesCleanly()
    {
        var ct = TestContext.Current.CancellationToken;
        var pdfPath = Path.Combine(_tempRoot, "graphic-novel.pdf");
        await File.WriteAllBytesAsync(pdfPath, CreateMinimalTwoPagePdfBytes(), ct);

        var service = CreateReaderService();
        await using (var session = await service.OpenLocalFileAsync(pdfPath, cancellationToken: ct))
        {
            Assert.Equal(ComicFormat.Pdf, session.GetSessionInfo().Format);
            Assert.Equal(2, session.Pages.Count);
            Assert.Equal("page-0001.png", session.Pages[0].FileName);
            Assert.Equal("page-0002.png", session.Pages[1].FileName);
            Assert.Equal(0, session.CoverCandidate?.Index);

            await using var page0 = await session.LoadCurrentPageAsync(ct);
            Assert.Equal(ComicImageFormat.Png, page0.Metadata.Format);
            Assert.True(page0.Metadata.Width > 0);
            Assert.True(page0.Metadata.Height > 0);

            var navNext = await session.MoveNextAsync(ct);
            Assert.Equal(1, navNext.CurrentPageIndex);
            await using var page1 = await session.LoadCurrentPageAsync(ct);
            Assert.Equal(ComicImageFormat.Png, page1.Metadata.Format);
            var navEnd = await session.MoveNextAsync(ct);
            Assert.Equal(1, navEnd.CurrentPageIndex);

            await session.CloseAsync(ct);
        }

        // File handle must be released after disposal (Windows lock verification).
        File.Delete(pdfPath);
        Assert.False(File.Exists(pdfPath));
    }

    /// <summary>
    /// Verifies that corrupt PDF files and unsupported formats (CB7 / plain text) fail gracefully.
    /// </summary>
    [Fact]
    public async Task Reader_RejectsCorruptPdfAndUnsupportedFormatsGracefully()
    {
        var ct = TestContext.Current.CancellationToken;
        var service = CreateReaderService();

        var corruptPdfPath = Path.Combine(_tempRoot, "corrupt.pdf");
        await File.WriteAllBytesAsync(corruptPdfPath, Encoding.ASCII.GetBytes("%PDF-1.4\nnot-valid-pdf-body"), ct);
        await Assert.ThrowsAsync<CorruptArchiveException>(() =>
            service.OpenLocalFileAsync(corruptPdfPath, cancellationToken: ct));

        var cb7Path = Path.Combine(_tempRoot, "unsupported.cb7");
        await File.WriteAllBytesAsync(cb7Path, [0x37, 0x7A, 0xBC, 0xAF, 0x27, 0x1C], ct);
        await Assert.ThrowsAsync<UnsupportedComicFormatException>(() =>
            service.OpenLocalFileAsync(cb7Path, cancellationToken: ct));

        var fakeExtensionPath = Path.Combine(_tempRoot, "fake.cbz");
        await File.WriteAllTextAsync(fakeExtensionPath, "plain text pretending to be a comic", ct);
        await Assert.ThrowsAsync<CorruptArchiveException>(() =>
            service.OpenLocalFileAsync(fakeExtensionPath, cancellationToken: ct));
    }

    /// <summary>
    /// Verifies that the reader opens equivalent CBZ, CBR, and PDF content identically across
    /// Google Drive, a second custom provider, and local offline storage without provider coupling.
    /// </summary>
    [Fact]
    public async Task Reader_OpensEquivalentComicsAcrossMultipleProvidersAndOfflineStorage()
    {
        var ct = TestContext.Current.CancellationToken;
        var png = ReaderTestFixtures.CreateValidPngBytes(80, 120);

        var cbzBytes = CreateCbzBytes([("01.png", png)]);
        var cbrBytes = CreateMinimalRar4Archive([("01.png", png)]);
        var pdfBytes = CreateMinimalTwoPagePdfBytes();

        var googleStorage = Substitute.For<IComicStorageProvider>();
        googleStorage.ProviderId.Returns("google-drive");
        googleStorage.OpenReadAsync(Arg.Is<ProviderContentReference>(r => r.ResourceId == "gd-cbz"), ct)
            .Returns(_ => Task.FromResult<Stream>(new MemoryStream(cbzBytes)));

        var altStorage = Substitute.For<IComicStorageProvider>();
        altStorage.ProviderId.Returns("alt-cloud");
        altStorage.OpenReadAsync(Arg.Is<ProviderContentReference>(r => r.ResourceId == "alt-cbr"), ct)
            .Returns(_ => Task.FromResult<Stream>(new MemoryStream(cbrBytes)));
        altStorage.OpenReadAsync(Arg.Is<ProviderContentReference>(r => r.ResourceId == "alt-pdf"), ct)
            .Returns(_ => Task.FromResult<Stream>(new MemoryStream(pdfBytes)));

        var localStorage = Substitute.For<ILocalComicStorage>();
        var offlineId = ComicId.Create("offline-pdf");
        localStorage.GetLocalContentAsync(Arg.Any<ComicId>(), ct).Returns((LocalComicContent?)null);
        localStorage.GetLocalContentAsync(offlineId, ct)
            .Returns(new LocalComicContent(
                offlineId,
                "Library/Comics/offline.pdf",
                new ComicFileInfo("offline.pdf", ComicFormat.Pdf, pdfBytes.Length),
                DateTimeOffset.UtcNow));
        localStorage.OpenLocalReadAsync(offlineId, ct)
            .Returns(_ => Task.FromResult<Stream>(new MemoryStream(pdfBytes)));

        var gdComic = CreateLibraryComic("gd-comic-1", "google-drive", "gd-cbz", "issue1.cbz", ComicFormat.Cbz);
        var altCbrComic = CreateLibraryComic("alt-comic-1", "alt-cloud", "alt-cbr", "issue2.cbr", ComicFormat.Cbr);
        var altPdfComic = CreateLibraryComic("alt-comic-2", "alt-cloud", "alt-pdf", "issue3.pdf", ComicFormat.Pdf);
        var offlineComic = CreateLibraryComic(offlineId.Value, "google-drive", "unused-remote", "offline.pdf", ComicFormat.Pdf);

        var repository = Substitute.For<IComicLibraryRepository>();
        repository.GetComicByIdAsync(gdComic.Id, ct).Returns(gdComic);
        repository.GetComicByIdAsync(altCbrComic.Id, ct).Returns(altCbrComic);
        repository.GetComicByIdAsync(altPdfComic.Id, ct).Returns(altPdfComic);
        repository.GetComicByIdAsync(offlineComic.Id, ct).Returns(offlineComic);

        var registry = new ComicProviderRegistry([], [googleStorage, altStorage]);
        var service = CreateReaderService(repository, localStorage, registry);

        await using var gdSession = await service.OpenComicAsync(gdComic.Id, ct);
        Assert.Equal(ComicFormat.Cbz, gdSession.GetSessionInfo().Format);
        Assert.Single(gdSession.Pages);

        await using var altCbrSession = await service.OpenComicAsync(altCbrComic.Id, ct);
        Assert.Equal(ComicFormat.Cbr, altCbrSession.GetSessionInfo().Format);
        Assert.Single(altCbrSession.Pages);

        await using var altPdfSession = await service.OpenComicAsync(altPdfComic.Id, ct);
        Assert.Equal(ComicFormat.Pdf, altPdfSession.GetSessionInfo().Format);
        Assert.Equal(2, altPdfSession.Pages.Count);

        await using var offlineSession = await service.OpenComicAsync(offlineComic.Id, ct);
        Assert.Equal(ComicFormat.Pdf, offlineSession.GetSessionInfo().Format);
        Assert.Equal(2, offlineSession.Pages.Count);
    }

    /// <summary>
    /// Verifies that <see cref="ReaderServiceCollectionExtensions.AddMComicReader"/> registers
    /// all three format adapters (CBZ, CBR, PDF) and the binary format detector.
    /// </summary>
    [Fact]
    public void ReaderDiRegistration_RegistersFormatDetectorAndAllApprovedAdapters()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(Substitute.For<IApplicationStoragePaths>());
        services.AddSingleton(Substitute.For<ILocalComicStorage>());
        services.AddSingleton(Substitute.For<IComicLibraryRepository>());
        services.AddSingleton(Substitute.For<IReadingProgressRepository>());
        services.AddMComicApplication();
        services.AddMComicReader();

        using var provider = services.BuildServiceProvider();
        var detector = provider.GetRequiredService<IComicFormatDetector>();
        var adapters = provider.GetServices<IComicFormatAdapter>().ToList();

        Assert.NotNull(detector);
        Assert.Contains(adapters, a => a.SupportedFormat == ComicFormat.Cbz);
        Assert.Contains(adapters, a => a.SupportedFormat == ComicFormat.Cbr);
        Assert.Contains(adapters, a => a.SupportedFormat == ComicFormat.Pdf);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempRoot))
            {
                Directory.Delete(_tempRoot, recursive: true);
            }
        }
        catch (IOException)
        {
            // Ignore best-effort temp cleanup failure.
        }
    }

    /// <summary>
    /// Builds a configured <see cref="ComicReaderService"/> wired with real format detection and CBZ/CBR/PDF adapters.
    /// </summary>
    /// <param name="repository">Optional library repository substitute.</param>
    /// <param name="localStorage">Optional local storage substitute.</param>
    /// <param name="providerRegistry">Optional provider registry.</param>
    /// <returns>An initialized <see cref="IComicReaderService"/>.</returns>
    private IComicReaderService CreateReaderService(
        IComicLibraryRepository? repository = null,
        ILocalComicStorage? localStorage = null,
        IComicProviderRegistry? providerRegistry = null)
    {
        var paths = Substitute.For<IApplicationStoragePaths>();
        paths.CacheDirectory.Returns(Path.Combine(_tempRoot, "cache"));
        paths.AppDataDirectory.Returns(Path.Combine(_tempRoot, "data"));

        var options = Options.Create(new ReaderOptions { PrefetchAheadCount = 0 });
        var leaseTracker = new FallbackStorageResourceLeaseTracker();
        var comparer = new NaturalPageOrderComparer();
        var imageInspector = new ImageMetadataInspector();
        var pageCache = new ReaderPageCache(paths, leaseTracker, options, NullLogger<ReaderPageCache>.Instance);
        var detector = new ComicFormatDetector();
        var adapters = new IComicFormatAdapter[]
        {
            new CbzComicFormatAdapter(comparer, imageInspector, pageCache, options),
            new CbrComicFormatAdapter(comparer, imageInspector, pageCache, options),
            new PdfComicFormatAdapter(pageCache, options),
        };

        var factory = new ComicContentSourceFactory(
            localStorage ?? Substitute.For<ILocalComicStorage>(),
            providerRegistry ?? new ComicProviderRegistry([], []),
            paths,
            leaseTracker,
            comparer,
            imageInspector,
            pageCache,
            options,
            detector,
            adapters);

        var progressService = Substitute.For<IReadingProgressService>();
        progressService.GetProgressAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns<ReadingProgressDto>(_ => throw new NotFoundException("ReadingProgress", "none"));

        return new ComicReaderService(
            repository ?? Substitute.For<IComicLibraryRepository>(),
            progressService,
            factory,
            imageInspector,
            Substitute.For<IDateTimeProvider>(),
            options,
            NullLogger<ComicReaderService>.Instance);
    }

    /// <summary>
    /// Creates a minimal <see cref="ComicBook"/> entity for cross-provider tests.
    /// </summary>
    /// <param name="id">The comic identifier.</param>
    /// <param name="providerId">The provider identifier.</param>
    /// <param name="resourceId">The provider resource identifier.</param>
    /// <param name="fileName">The comic file name.</param>
    /// <param name="format">The comic format.</param>
    /// <returns>A configured <see cref="ComicBook"/>.</returns>
    private static ComicBook CreateLibraryComic(
        string id,
        string providerId,
        string resourceId,
        string fileName,
        ComicFormat format)
    {
        return new ComicBook(
            ComicId.Create(id),
            id,
            new ProviderContentReference(providerId, resourceId),
            new ComicFileInfo(fileName, format),
            DateTimeOffset.UtcNow);
    }

    /// <summary>
    /// Creates an in-memory CBZ archive byte array containing the supplied entries.
    /// </summary>
    /// <param name="entries">The entry name and byte payload pairs.</param>
    /// <returns>The ZIP/CBZ archive bytes.</returns>
    private static byte[] CreateCbzBytes(IReadOnlyList<(string Name, byte[] Data)> entries)
    {
        using var ms = new MemoryStream();
        using (var zip = new System.IO.Compression.ZipArchive(ms, System.IO.Compression.ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, data) in entries)
            {
                var entry = zip.CreateEntry(name);
                using var stream = entry.Open();
                stream.Write(data, 0, data.Length);
            }
        }

        return ms.ToArray();
    }

    /// <summary>
    /// Constructs a valid minimal RAR4 archive using Store compression (<c>0x30</c>) for deterministic CBR tests.
    /// </summary>
    /// <param name="entries">The entry name and raw file content pairs.</param>
    /// <param name="markEncrypted">When <see langword="true"/>, sets the RAR4 encrypted file flag (<c>0x0004</c>).</param>
    /// <returns>The complete RAR4 archive bytes.</returns>
    private static byte[] CreateMinimalRar4Archive(
        IReadOnlyList<(string Name, byte[] Data)> entries,
        bool markEncrypted = false)
    {
        using var ms = new MemoryStream();

        // RAR4 Marker block: Rar!\x1A\x07\x00
        ms.Write([0x52, 0x61, 0x72, 0x21, 0x1A, 0x07, 0x00]);

        // RAR4 Main Archive Header (type 0x73, size 13)
        var mainBody = new byte[11];
        mainBody[0] = 0x73; // HEAD_TYPE = MAIN_HEAD
        BinaryPrimitives.WriteUInt16LittleEndian(mainBody.AsSpan(1, 2), 0x0000); // FLAGS
        BinaryPrimitives.WriteUInt16LittleEndian(mainBody.AsSpan(3, 2), 13);     // HEAD_SIZE
        WriteRar4Block(ms, mainBody);

        // RAR4 File Headers (type 0x74, method 0x30 = Store)
        foreach (var (name, data) in entries)
        {
            var nameBytes = Encoding.UTF8.GetBytes(name);
            var headerSize = (ushort)(32 + nameBytes.Length);
            var fileBody = new byte[headerSize - 2];

            fileBody[0] = 0x74; // HEAD_TYPE = FILE_HEAD
            ushort flags = 0x8000; // LHD_LONG_BLOCK
            if (markEncrypted)
            {
                flags |= 0x0004; // LHD_PASSWORD
            }

            BinaryPrimitives.WriteUInt16LittleEndian(fileBody.AsSpan(1, 2), flags);
            BinaryPrimitives.WriteUInt16LittleEndian(fileBody.AsSpan(3, 2), headerSize);
            BinaryPrimitives.WriteUInt32LittleEndian(fileBody.AsSpan(5, 4), (uint)data.Length); // PACK_SIZE
            BinaryPrimitives.WriteUInt32LittleEndian(fileBody.AsSpan(9, 4), (uint)data.Length); // UNP_SIZE
            fileBody[13] = 0x00; // HOST_OS = MS-DOS
            var fileCrc = ComputeCrc32(data);
            BinaryPrimitives.WriteUInt32LittleEndian(fileBody.AsSpan(14, 4), fileCrc); // FILE_CRC
            BinaryPrimitives.WriteUInt32LittleEndian(fileBody.AsSpan(18, 4), 0);       // FTIME
            fileBody[22] = 20;   // UNP_VER = 2.0
            fileBody[23] = 0x30; // METHOD = Store
            BinaryPrimitives.WriteUInt16LittleEndian(fileBody.AsSpan(24, 2), (ushort)nameBytes.Length); // NAME_SIZE
            BinaryPrimitives.WriteUInt32LittleEndian(fileBody.AsSpan(26, 4), 0x20); // ATTR
            nameBytes.CopyTo(fileBody, 30);

            WriteRar4Block(ms, fileBody);
            ms.Write(data, 0, data.Length);
        }

        // RAR4 End-of-Archive block (type 0x7B, flags 0x4000, size 7)
        var endBody = new byte[5];
        endBody[0] = 0x7B;
        BinaryPrimitives.WriteUInt16LittleEndian(endBody.AsSpan(1, 2), 0x4000);
        BinaryPrimitives.WriteUInt16LittleEndian(endBody.AsSpan(3, 2), 7);
        WriteRar4Block(ms, endBody);

        return ms.ToArray();
    }

    /// <summary>
    /// Writes a RAR4 header block prefixed by its lower-16-bit CRC32 checksum.
    /// </summary>
    /// <param name="destination">The target stream.</param>
    /// <param name="body">The header body excluding the 2-byte CRC prefix.</param>
    private static void WriteRar4Block(Stream destination, byte[] body)
    {
        var crc = (ushort)(ComputeCrc32(body) & 0xFFFF);
        Span<byte> crcBytes = stackalloc byte[2];
        BinaryPrimitives.WriteUInt16LittleEndian(crcBytes, crc);
        destination.Write(crcBytes);
        destination.Write(body, 0, body.Length);
    }

    /// <summary>
    /// Computes standard IEEE 802.3 CRC32 for RAR4 header and file integrity fields.
    /// </summary>
    /// <param name="data">The bytes to hash.</param>
    /// <returns>The 32-bit CRC value.</returns>
    private static uint ComputeCrc32(ReadOnlySpan<byte> data)
    {
        uint crc = 0xFFFFFFFF;
        foreach (var b in data)
        {
            crc ^= b;
            for (var bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
            }
        }

        return ~crc;
    }

    /// <summary>
    /// Builds a valid minimal 2-page PDF 1.4 document with proper xref offsets for deterministic PDFium rendering tests.
    /// </summary>
    /// <returns>The raw PDF document bytes.</returns>
    private static byte[] CreateMinimalTwoPagePdfBytes()
    {
        var objects = new[]
        {
            "1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n",
            "2 0 obj\n<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>\nendobj\n",
            "3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 144 216] >>\nendobj\n",
            "4 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 144 216] >>\nendobj\n",
        };

        var sb = new StringBuilder();
        sb.Append("%PDF-1.4\n");

        var offsets = new List<int> { 0 };
        foreach (var obj in objects)
        {
            offsets.Add(Encoding.ASCII.GetByteCount(sb.ToString()));
            sb.Append(obj);
        }

        var xrefOffset = Encoding.ASCII.GetByteCount(sb.ToString());
        sb.Append($"xref\n0 {offsets.Count}\n");
        sb.Append("0000000000 65535 f \n");
        for (var i = 1; i < offsets.Count; i++)
        {
            sb.Append($"{offsets[i]:D10} 00000 n \n");
        }

        sb.Append($"trailer\n<< /Size {offsets.Count} /Root 1 0 R >>\nstartxref\n{xrefOffset}\n%%EOF\n");
        return Encoding.ASCII.GetBytes(sb.ToString());
    }
}
