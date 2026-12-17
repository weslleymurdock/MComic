using MComic.Application.Abstractions.Common;

namespace MComic.Application.Services;

/// <summary>
/// Default <see cref="IDateTimeProvider"/> implementation backed by <see cref="DateTimeOffset.UtcNow"/>.
/// </summary>
public sealed class SystemDateTimeProvider : IDateTimeProvider
{
    /// <inheritdoc />
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}
