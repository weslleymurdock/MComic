using MComic.Application.Abstractions.Storage;

namespace MComic.Infrastructure.Storage;

/// <summary>
/// Tracks storage file paths currently in active use by downloads, local reads, or reader sessions
/// so maintenance and cache cleanup routines never delete active files.
/// </summary>
public interface IActiveStorageResourceTracker : IStorageResourceLeaseTracker;
