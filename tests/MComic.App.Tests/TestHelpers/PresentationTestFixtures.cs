using MComic.Application.Contracts;
using MComic.Domain.Enums;
using MComic.Services.Interaction;
using MComic.Services.Settings;

namespace MComic.App.Tests.TestHelpers;

/// <summary>
/// Synchronous <see cref="IUiDispatcher"/> test double that executes actions immediately on the calling thread.
/// </summary>
public sealed class ImmediateUiDispatcher : IUiDispatcher
{
    /// <inheritdoc />
    public void Dispatch(Action action)
    {
        action();
    }
}

/// <summary>
/// In-memory <see cref="IPreferencesStore"/> test double for deterministic settings persistence tests.
/// </summary>
public sealed class InMemoryPreferencesStore : IPreferencesStore
{
    /// <summary>
    /// Backing store for string preferences.
    /// </summary>
    private readonly Dictionary<string, string> _strings = new(StringComparer.Ordinal);

    /// <summary>
    /// Backing store for boolean preferences.
    /// </summary>
    private readonly Dictionary<string, bool> _bools = new(StringComparer.Ordinal);

    /// <inheritdoc />
    public string GetString(string key, string defaultValue)
    {
        return _strings.TryGetValue(key, out var value) ? value : defaultValue;
    }

    /// <inheritdoc />
    public void SetString(string key, string value)
    {
        _strings[key] = value;
    }

    /// <inheritdoc />
    public bool GetBool(string key, bool defaultValue)
    {
        return _bools.TryGetValue(key, out var value) ? value : defaultValue;
    }

    /// <inheritdoc />
    public void SetBool(string key, bool value)
    {
        _bools[key] = value;
    }
}

/// <summary>
/// Factory methods for creating consistent DTO fixtures in presentation unit tests.
/// </summary>
public static class PresentationTestFixtures
{
    /// <summary>
    /// Creates a sample <see cref="ComicDetailsDto"/> with customizable state.
    /// </summary>
    /// <param name="id">The comic identifier.</param>
    /// <param name="title">The comic title.</param>
    /// <param name="isFavorite">Whether the comic is a favorite.</param>
    /// <param name="isOffline">Whether the comic is available offline.</param>
    /// <param name="hasStarted">Whether reading has started.</param>
    /// <param name="isCompleted">Whether reading is completed.</param>
    /// <param name="completionPercentage">The reading completion percentage.</param>
    /// <param name="createdAt">Optional creation timestamp.</param>
    /// <param name="lastReadAt">Optional last read timestamp.</param>
    /// <returns>A populated <see cref="ComicDetailsDto"/>.</returns>
    public static ComicDetailsDto CreateComicDetails(
        string id,
        string title,
        bool isFavorite = false,
        bool isOffline = false,
        bool hasStarted = false,
        bool isCompleted = false,
        double completionPercentage = 0.0,
        DateTimeOffset? createdAt = null,
        DateTimeOffset? lastReadAt = null)
    {
        var created = createdAt ?? new DateTimeOffset(2026, 1, 10, 12, 0, 0, TimeSpan.Zero);
        var readAt = lastReadAt ?? created;

        return new ComicDetailsDto(
            Id: id,
            Title: title,
            Description: $"Description for {title}",
            Format: ComicFormat.Cbz,
            FileName: $"{id}.cbz",
            FileSizeBytes: 1024 * 512,
            PageCount: 20,
            ProviderId: "google-drive",
            ResourceId: $"res-{id}",
            CoverResourceId: null,
            SeriesId: "series-1",
            VolumeNumber: 1,
            IssueNumber: "1",
            ReadingOrder: 1,
            Metadata: new ComicMetadataDto(
                Writers: ["Jane Writer"],
                Artists: ["John Artist"],
                Publisher: "MComic Press",
                PublishedDate: new DateOnly(2025, 5, 1),
                Language: "en-US",
                Summary: "Editorial summary",
                Genres: ["Adventure"],
                Tags: ["Classic"]),
            ReadingProgress: new ReadingProgressDto(
                ComicId: id,
                CurrentPageIndex: hasStarted ? 4 : 0,
                TotalPages: 20,
                LastPosition: 0.0,
                ReadingDirection: ReadingDirection.LeftToRight,
                HasStarted: hasStarted,
                IsCompleted: isCompleted,
                CompletionPercentage: completionPercentage,
                LastUpdatedAt: readAt),
            IsFavorite: isFavorite,
            IsAvailableOffline: isOffline,
            CreatedAt: created,
            UpdatedAt: created);
    }
}
