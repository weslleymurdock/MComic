namespace MComic.Reader.Ordering;

/// <summary>
/// Defines a deterministic, culture-invariant natural ordering comparer for comic page names and archive entry paths.
/// </summary>
public interface INaturalPageOrderComparer : IComparer<string>;
