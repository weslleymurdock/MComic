using MComic.Application.Contracts;
using MComic.Domain.Enums;
using MComic.Mvvm;

namespace MComic.Models;

/// <summary>
/// Represents a bindable comic card item displayed across Home, Library, and Discover screens.
/// </summary>
public sealed class ComicCardItem : ObservableObject
{
    /// <summary>
    /// Backing field for <see cref="IsFavorite"/>.
    /// </summary>
    private bool _isFavorite;

    /// <summary>
    /// Backing field for <see cref="IsAvailableOffline"/>.
    /// </summary>
    private bool _isAvailableOffline;

    /// <summary>
    /// Backing field for <see cref="CoverBytes"/>.
    /// </summary>
    private byte[]? _coverBytes;

    /// <summary>
    /// Initializes a new instance of the <see cref="ComicCardItem"/> class from a detailed comic DTO.
    /// </summary>
    /// <param name="details">The comic details DTO.</param>
    public ComicCardItem(ComicDetailsDto details)
    {
        ArgumentNullException.ThrowIfNull(details);

        Id = details.Id;
        Title = details.Title;
        Format = details.Format;
        PageCount = details.PageCount;
        ProviderId = details.ProviderId;
        ResourceId = details.ResourceId;
        CoverResourceId = details.CoverResourceId;
        _isFavorite = details.IsFavorite;
        _isAvailableOffline = details.IsAvailableOffline;
        CompletionPercentage = details.ReadingProgress.CompletionPercentage;
        HasStarted = details.ReadingProgress.HasStarted;
        IsCompleted = details.ReadingProgress.IsCompleted;
        CreatedAt = details.CreatedAt;
        LastReadAt = details.ReadingProgress.HasStarted ? details.ReadingProgress.LastUpdatedAt : null;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ComicCardItem"/> class from a comic summary DTO.
    /// </summary>
    /// <param name="summary">The comic summary DTO.</param>
    /// <param name="isAvailableOffline">Whether the comic is currently available offline.</param>
    public ComicCardItem(ComicSummaryDto summary, bool isAvailableOffline = false)
    {
        ArgumentNullException.ThrowIfNull(summary);

        Id = summary.Id;
        Title = summary.Title;
        Format = summary.Format;
        PageCount = summary.PageCount;
        ProviderId = summary.ProviderId;
        ResourceId = summary.ResourceId;
        CoverResourceId = summary.CoverResourceId;
        _isFavorite = summary.IsFavorite;
        _isAvailableOffline = isAvailableOffline;
        CompletionPercentage = summary.CompletionPercentage;
        HasStarted = summary.CompletionPercentage > 0.0 || summary.IsCompleted;
        IsCompleted = summary.IsCompleted;
        CreatedAt = DateTimeOffset.MinValue;
        LastReadAt = null;
    }

    /// <summary>
    /// Gets the unique comic identifier.
    /// </summary>
    public string Id { get; }

    /// <summary>
    /// Gets the comic title.
    /// </summary>
    public string Title { get; }

    /// <summary>
    /// Gets the comic format.
    /// </summary>
    public ComicFormat Format { get; }

    /// <summary>
    /// Gets the formatted uppercase label for <see cref="Format"/>.
    /// </summary>
    public string FormatLabel => Format.ToString().ToUpperInvariant();

    /// <summary>
    /// Gets the total page count.
    /// </summary>
    public int PageCount { get; }

    /// <summary>
    /// Gets the provider identifier.
    /// </summary>
    public string ProviderId { get; }

    /// <summary>
    /// Gets the provider-scoped resource identifier.
    /// </summary>
    public string ResourceId { get; }

    /// <summary>
    /// Gets the optional provider-scoped cover image resource identifier.
    /// </summary>
    public string? CoverResourceId { get; }

    /// <summary>
    /// Gets or sets a value indicating whether the comic is marked as a favorite.
    /// </summary>
    public bool IsFavorite
    {
        get => _isFavorite;
        set => SetProperty(ref _isFavorite, value);
    }

    /// <summary>
    /// Gets or sets a value indicating whether the comic is available offline.
    /// </summary>
    public bool IsAvailableOffline
    {
        get => _isAvailableOffline;
        set => SetProperty(ref _isAvailableOffline, value);
    }

    /// <summary>
    /// Gets the reading completion percentage (<c>0.0</c> to <c>100.0</c>).
    /// </summary>
    public double CompletionPercentage { get; }

    /// <summary>
    /// Gets the normalized reading progress (<c>0.0</c> to <c>1.0</c>) for progress bars.
    /// </summary>
    public double NormalizedProgress => Math.Clamp(CompletionPercentage / 100.0, 0.0, 1.0);

    /// <summary>
    /// Gets a value indicating whether reading has started.
    /// </summary>
    public bool HasStarted { get; }

    /// <summary>
    /// Gets a value indicating whether reading is completed.
    /// </summary>
    public bool IsCompleted { get; }

    /// <summary>
    /// Gets the timestamp when the comic was added to the library.
    /// </summary>
    public DateTimeOffset CreatedAt { get; }

    /// <summary>
    /// Gets the optional timestamp when the comic was last read.
    /// </summary>
    public DateTimeOffset? LastReadAt { get; }

    /// <summary>
    /// Gets or sets the lazily loaded cover image bytes, or <see langword="null"/> when unavailable.
    /// </summary>
    public byte[]? CoverBytes
    {
        get => _coverBytes;
        set
        {
            if (SetProperty(ref _coverBytes, value))
            {
                OnPropertyChanged(nameof(HasCover));
            }
        }
    }

    /// <summary>
    /// Gets a value indicating whether cover image bytes are currently loaded.
    /// </summary>
    public bool HasCover => _coverBytes is { Length: > 0 };
}

/// <summary>
/// Represents a bindable collection item displayed on Home and Discover screens.
/// </summary>
/// <param name="Id">The unique collection identifier.</param>
/// <param name="Name">The display name of the collection.</param>
/// <param name="Description">The optional description of the collection.</param>
/// <param name="ComicCount">The number of comics in the collection.</param>
/// <param name="ProviderId">The optional provider identifier.</param>
/// <param name="SourceResourceId">The optional provider-scoped collection resource identifier.</param>
public sealed record CollectionCardItem(
    string Id,
    string Name,
    string? Description,
    int ComicCount,
    string? ProviderId,
    string? SourceResourceId)
{
    /// <summary>
    /// Creates a <see cref="CollectionCardItem"/> from a <see cref="ComicCollectionDto"/>.
    /// </summary>
    /// <param name="dto">The collection DTO.</param>
    /// <returns>The mapped <see cref="CollectionCardItem"/>.</returns>
    public static CollectionCardItem FromDto(ComicCollectionDto dto)
    {
        ArgumentNullException.ThrowIfNull(dto);
        return new CollectionCardItem(
            dto.Id,
            dto.Name,
            dto.Description,
            dto.ComicCount,
            dto.ProviderId,
            dto.SourceResourceId);
    }
}

/// <summary>
/// Represents an active, failed, or completed download item displayed on the Downloads screen.
/// </summary>
public sealed class DownloadEntryItem : ObservableObject
{
    /// <summary>
    /// Backing field for <see cref="Status"/>.
    /// </summary>
    private DownloadItemStatus _status;

    /// <summary>
    /// Backing field for <see cref="ProgressPercentage"/>.
    /// </summary>
    private double? _progressPercentage;

    /// <summary>
    /// Backing field for <see cref="BytesDownloaded"/>.
    /// </summary>
    private long _bytesDownloaded;

    /// <summary>
    /// Backing field for <see cref="TotalBytes"/>.
    /// </summary>
    private long? _totalBytes;

    /// <summary>
    /// Backing field for <see cref="ErrorMessage"/>.
    /// </summary>
    private string? _errorMessage;

    /// <summary>
    /// Initializes a new instance of the <see cref="DownloadEntryItem"/> class.
    /// </summary>
    /// <param name="comicId">The unique comic identifier.</param>
    /// <param name="title">The comic display title.</param>
    /// <param name="status">The initial download status.</param>
    /// <param name="fileSizeBytes">The optional file size in bytes.</param>
    public DownloadEntryItem(
        string comicId,
        string title,
        DownloadItemStatus status,
        long? fileSizeBytes = null)
    {
        ComicId = comicId;
        Title = title;
        _status = status;
        _totalBytes = fileSizeBytes;
    }

    /// <summary>
    /// Gets the unique comic identifier.
    /// </summary>
    public string ComicId { get; }

    /// <summary>
    /// Gets the comic display title.
    /// </summary>
    public string Title { get; }

    /// <summary>
    /// Gets or sets the current download status.
    /// </summary>
    public DownloadItemStatus Status
    {
        get => _status;
        set
        {
            if (SetProperty(ref _status, value))
            {
                OnPropertyChanged(nameof(IsDownloading));
                OnPropertyChanged(nameof(IsFailed));
                OnPropertyChanged(nameof(IsCompleted));
            }
        }
    }

    /// <summary>
    /// Gets or sets the completion percentage (<c>0.0</c> to <c>100.0</c>), or <see langword="null"/> when indeterminate.
    /// </summary>
    public double? ProgressPercentage
    {
        get => _progressPercentage;
        set
        {
            if (SetProperty(ref _progressPercentage, value))
            {
                OnPropertyChanged(nameof(NormalizedProgress));
                OnPropertyChanged(nameof(HasKnownProgress));
            }
        }
    }

    /// <summary>
    /// Gets the normalized progress (<c>0.0</c> to <c>1.0</c>) for progress bars.
    /// </summary>
    public double NormalizedProgress => Math.Clamp((_progressPercentage ?? 0.0) / 100.0, 0.0, 1.0);

    /// <summary>
    /// Gets a value indicating whether total download progress is determinable.
    /// </summary>
    public bool HasKnownProgress => _progressPercentage.HasValue;

    /// <summary>
    /// Gets or sets the bytes downloaded so far.
    /// </summary>
    public long BytesDownloaded
    {
        get => _bytesDownloaded;
        set => SetProperty(ref _bytesDownloaded, value);
    }

    /// <summary>
    /// Gets or sets the optional total size in bytes.
    /// </summary>
    public long? TotalBytes
    {
        get => _totalBytes;
        set => SetProperty(ref _totalBytes, value);
    }

    /// <summary>
    /// Gets or sets the user-facing error message when the download fails.
    /// </summary>
    public string? ErrorMessage
    {
        get => _errorMessage;
        set => SetProperty(ref _errorMessage, value);
    }

    /// <summary>
    /// Gets a value indicating whether the download is currently active.
    /// </summary>
    public bool IsDownloading => _status == DownloadItemStatus.Downloading;

    /// <summary>
    /// Gets a value indicating whether the download failed.
    /// </summary>
    public bool IsFailed => _status == DownloadItemStatus.Failed;

    /// <summary>
    /// Gets a value indicating whether the download completed.
    /// </summary>
    public bool IsCompleted => _status == DownloadItemStatus.Completed;
}

/// <summary>
/// Represents a single page slot used by the vertical reader's bounded page window.
/// </summary>
/// <param name="pageIndex">The zero-based page index.</param>
/// <param name="displayPageNumber">The one-based display page number.</param>
public sealed class ReaderPageSlot(int pageIndex, int displayPageNumber) : ObservableObject
{
    /// <summary>
    /// Backing field for <see cref="ImageBytes"/>.
    /// </summary>
    private byte[]? _imageBytes;

    /// <summary>
    /// Backing field for <see cref="IsLoading"/>.
    /// </summary>
    private bool _isLoading;

    /// <summary>
    /// Backing field for <see cref="HasError"/>.
    /// </summary>
    private bool _hasError;

    /// <summary>
    /// Gets the zero-based page index.
    /// </summary>
    public int PageIndex { get; } = pageIndex;

    /// <summary>
    /// Gets the one-based page number shown to the user.
    /// </summary>
    public int DisplayPageNumber { get; } = displayPageNumber;

    /// <summary>
    /// Gets or sets the currently loaded page image bytes, or <see langword="null"/> when evicted from the bounded window.
    /// </summary>
    public byte[]? ImageBytes
    {
        get => _imageBytes;
        set
        {
            if (SetProperty(ref _imageBytes, value))
            {
                OnPropertyChanged(nameof(IsLoaded));
            }
        }
    }

    /// <summary>
    /// Gets a value indicating whether image bytes are currently resident in this slot.
    /// </summary>
    public bool IsLoaded => _imageBytes is { Length: > 0 };

    /// <summary>
    /// Gets or sets a value indicating whether this page slot is currently loading.
    /// </summary>
    public bool IsLoading
    {
        get => _isLoading;
        set => SetProperty(ref _isLoading, value);
    }

    /// <summary>
    /// Gets or sets a value indicating whether loading this page slot failed.
    /// </summary>
    public bool HasError
    {
        get => _hasError;
        set => SetProperty(ref _hasError, value);
    }

    /// <summary>
    /// Releases the loaded image bytes so memory is bounded in vertical scrolling mode.
    /// </summary>
    public void ClearImage()
    {
        ImageBytes = null;
        IsLoading = false;
        HasError = false;
    }
}
