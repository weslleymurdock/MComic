using MComic.Application.Exceptions;
using MComic.Domain.ValueObjects;
using MComic.Infrastructure.Providers.GoogleDrive;
using Xunit;

namespace MComic.Infrastructure.Tests.Providers.GoogleDrive;

/// <summary>
/// Unit tests for <see cref="GoogleDriveUrlParser"/> covering public folder URLs, file URLs, query parameters, and invalid inputs.
/// </summary>
public sealed class GoogleDriveUrlParserTests
{
    /// <summary>
    /// Stores the parser instance under test.
    /// </summary>
    private readonly GoogleDriveUrlParser _parser = new();

    /// <summary>
    /// Verifies that common public Google Drive folder URL formats are parsed with the expected identifier and kind.
    /// </summary>
    /// <param name="url">The public folder URL to parse.</param>
    /// <param name="expectedId">The expected extracted folder identifier.</param>
    [Theory]
    [InlineData("https://drive.google.com/drive/folders/1AbCdEfGhIjKlMnOpQrStUvWxYz", "1AbCdEfGhIjKlMnOpQrStUvWxYz")]
    [InlineData("https://drive.google.com/drive/folders/1AbCdEfGhIjKlMnOpQrStUvWxYz?usp=sharing", "1AbCdEfGhIjKlMnOpQrStUvWxYz")]
    [InlineData("https://drive.google.com/drive/u/0/folders/1Folder_Id-01?usp=drive_link&utm_source=share", "1Folder_Id-01")]
    [InlineData("https://drive.google.com/drive/mobile/folders/1MobileFolder99?hl=pt-BR", "1MobileFolder99")]
    [InlineData("https://drive.google.com/folderview?id=1LegacyFolderId&usp=sharing", "1LegacyFolderId")]
    public void Parse_ValidPublicFolderUrls_ExtractsFolderId(string url, string expectedId)
    {
        var parsed = _parser.Parse(url);

        Assert.Equal(expectedId, parsed.ResourceId);
        Assert.Equal(GoogleDriveResourceKind.Folder, parsed.Kind);
        Assert.NotNull(parsed.CanonicalUri);
    }

    /// <summary>
    /// Verifies that common direct Google Drive file and download URLs are parsed with the expected identifier and kind.
    /// </summary>
    /// <param name="url">The public file URL to parse.</param>
    /// <param name="expectedId">The expected extracted file identifier.</param>
    /// <param name="expectedKind">The expected inferred resource kind.</param>
    [Theory]
    [InlineData("https://drive.google.com/file/d/1FileAbc_123-XYZ/view?usp=sharing", "1FileAbc_123-XYZ", GoogleDriveResourceKind.File)]
    [InlineData("https://drive.google.com/file/d/1FileAbc_123-XYZ/edit", "1FileAbc_123-XYZ", GoogleDriveResourceKind.File)]
    [InlineData("https://drive.google.com/file/u/0/d/1FileAbc_123-XYZ/preview?pli=1", "1FileAbc_123-XYZ", GoogleDriveResourceKind.File)]
    [InlineData("https://drive.google.com/uc?id=1DirectFile99&export=download", "1DirectFile99", GoogleDriveResourceKind.DirectDownload)]
    [InlineData("https://drive.usercontent.google.com/download?id=1UserContentFile&export=download&confirm=t", "1UserContentFile", GoogleDriveResourceKind.DirectDownload)]
    [InlineData("https://drive.google.com/open?id=1GenericOpenId&authuser=0", "1GenericOpenId", GoogleDriveResourceKind.Unknown)]
    public void Parse_ValidFileAndDownloadUrls_ExtractsFileId(
        string url,
        string expectedId,
        GoogleDriveResourceKind expectedKind)
    {
        var parsed = _parser.Parse(url);

        Assert.Equal(expectedId, parsed.ResourceId);
        Assert.Equal(expectedKind, parsed.Kind);
        Assert.NotNull(parsed.CanonicalUri);
    }

    /// <summary>
    /// Verifies that optional <c>resourcekey</c> query parameters are preserved alongside tracking parameters.
    /// </summary>
    [Fact]
    public void Parse_UrlWithResourceKeyAndTrackingParams_ExtractsResourceKey()
    {
        var url = "https://drive.google.com/drive/folders/1PublicFolderId?usp=sharing&resourcekey=0-AbCdEf1234&utm_campaign=comics";

        var parsed = _parser.Parse(url);

        Assert.Equal("1PublicFolderId", parsed.ResourceId);
        Assert.Equal("0-AbCdEf1234", parsed.ResourceKey);
        Assert.Equal(GoogleDriveResourceKind.Folder, parsed.Kind);
    }

    /// <summary>
    /// Verifies that invalid URLs, unsupported hosts, non-HTTP schemes, and missing identifiers raise <see cref="ValidationException"/>.
    /// </summary>
    /// <param name="invalidInput">The invalid URL or identifier string.</param>
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("https://example.com/drive/folders/1AbCdEfGhIj")]
    [InlineData("https://evil-drive.google.com/file/d/1AbCdEfGhIj/view")]
    [InlineData("ftp://drive.google.com/drive/folders/1AbCdEfGhIj")]
    [InlineData("https://drive.google.com/drive/folders/")]
    [InlineData("https://drive.google.com/file/d/")]
    [InlineData("https://drive.google.com/open?usp=sharing")]
    [InlineData("https://drive.google.com/uc?export=download")]
    [InlineData("https://drive.google.com/drive/folders/..")]
    [InlineData("https://drive.google.com/drive/folders/ab")]
    [InlineData("not a valid id!")]
    public void Parse_InvalidOrMissingIdentifier_ThrowsValidationException(string invalidInput)
    {
        Assert.False(_parser.TryParse(invalidInput, out var parsed));
        Assert.Null(parsed);
        Assert.Throws<ValidationException>(() => _parser.Parse(invalidInput));
    }

    /// <summary>
    /// Verifies that <see cref="GoogleDriveUrlParser.ParseReference"/> rejects references belonging to another provider.
    /// </summary>
    [Fact]
    public void ParseReference_WrongProviderId_ThrowsValidationException()
    {
        var reference = new ProviderContentReference("dropbox", "1AbCdEfGhIj");

        Assert.Throws<ValidationException>(() => _parser.ParseReference(reference));
    }

    /// <summary>
    /// Verifies that <see cref="GoogleDriveUrlParser.ParseReference"/> extracts the resource key from <see cref="ProviderContentReference.SourceUri"/>.
    /// </summary>
    [Fact]
    public void ParseReference_WithSourceUri_PreservesResourceKey()
    {
        var reference = new ProviderContentReference(
            GoogleDriveProviderConstants.ProviderId,
            "1FolderId123",
            new Uri("https://drive.google.com/drive/folders/1FolderId123?resourcekey=0-Key999&usp=sharing"));

        var parsed = _parser.ParseReference(reference);

        Assert.Equal("1FolderId123", parsed.ResourceId);
        Assert.Equal("0-Key999", parsed.ResourceKey);
        Assert.Equal(GoogleDriveResourceKind.Folder, parsed.Kind);
    }
}
