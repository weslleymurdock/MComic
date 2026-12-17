using MComic.Domain.ValueObjects;

namespace MComic.Application.Abstractions.Persistence;

/// <summary>
/// Defines persistence operations for reading progress records.
/// </summary>
public interface IReadingProgressRepository
{
    /// <summary>
    /// Retrieves the saved reading progress for a specific comic book.
    /// </summary>
    /// <param name="comicId">The unique comic book identifier.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>The saved <see cref="ReadingProgress"/>, or <see langword="null"/> if none exists.</returns>
    Task<ReadingProgress?> GetByComicIdAsync(ComicId comicId, CancellationToken cancellationToken);

    /// <summary>
    /// Persists the reading progress for a comic book.
    /// </summary>
    /// <param name="progress">The reading progress snapshot to save.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A task representing the asynchronous save operation.</returns>
    Task SaveAsync(ReadingProgress progress, CancellationToken cancellationToken);
}
