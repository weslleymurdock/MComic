using MComic.Domain.Enums;
using MComic.Domain.ValueObjects;

namespace MComic.Reader.Models;

/// <summary>
/// Represents a read-only snapshot of an open or closed comic reader session.
/// </summary>
/// <param name="ComicId">The unique comic book identifier.</param>
/// <param name="Title">The display title of the comic book.</param>
/// <param name="Format">The comic book format being read.</param>
/// <param name="PageCount">The total number of discovered pages.</param>
/// <param name="CurrentPageIndex">The current zero-based page index.</param>
/// <param name="ReadingDirection">The active reading direction.</param>
/// <param name="ReadingMode">The active reading mode.</param>
/// <param name="HasStarted">Whether reading has started.</param>
/// <param name="IsCompleted">Whether the comic has reached completion.</param>
/// <param name="IsClosed">Whether the reader session has been closed.</param>
/// <param name="CoverCandidate">The identified cover page candidate, if any.</param>
public sealed record ReaderSessionInfo(
    ComicId ComicId,
    string Title,
    ComicFormat Format,
    int PageCount,
    int CurrentPageIndex,
    ReadingDirection ReadingDirection,
    ReadingMode ReadingMode,
    bool HasStarted,
    bool IsCompleted,
    bool IsClosed,
    ReaderPageInfo? CoverCandidate);
