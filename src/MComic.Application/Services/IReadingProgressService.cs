using MComic.Application.Contracts;

namespace MComic.Application.Services;

/// <summary>
/// Defines application use cases for retrieving and updating comic reading progress.
/// </summary>
public interface IReadingProgressService
{
    /// <summary>
    /// Retrieves the current reading progress for a comic book.
    /// </summary>
    /// <param name="comicId">The unique comic book identifier.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>The current reading progress DTO.</returns>
    Task<ReadingProgressDto> GetProgressAsync(string comicId, CancellationToken cancellationToken);

    /// <summary>
    /// Updates the reading progress for a comic book to the specified page index and position.
    /// </summary>
    /// <param name="request">The reading progress update request.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>The updated reading progress DTO.</returns>
    Task<ReadingProgressDto> UpdateProgressAsync(
        UpdateReadingProgressRequest request,
        CancellationToken cancellationToken);

    /// <summary>
    /// Marks a comic book as completely read.
    /// </summary>
    /// <param name="comicId">The unique comic book identifier.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>The completed reading progress DTO.</returns>
    Task<ReadingProgressDto> MarkAsCompletedAsync(string comicId, CancellationToken cancellationToken);

    /// <summary>
    /// Resets a comic book's reading progress back to the unread state.
    /// </summary>
    /// <param name="comicId">The unique comic book identifier.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>The reset reading progress DTO.</returns>
    Task<ReadingProgressDto> ResetProgressAsync(string comicId, CancellationToken cancellationToken);
}
