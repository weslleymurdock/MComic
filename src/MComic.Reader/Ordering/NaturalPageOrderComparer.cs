using System.Globalization;

namespace MComic.Reader.Ordering;

/// <summary>
/// Provides deterministic, culture-invariant natural sorting for comic page paths and file names.
/// </summary>
/// <remarks>
/// Ordering rules:
/// <list type="number">
/// <item>Path separators (<c>/</c> and <c>\</c>) are normalized and paths are compared segment by segment.</item>
/// <item>For leaf file names, the file name stem is compared naturally before comparing file extensions.</item>
/// <item>Consecutive ASCII digits are compared numerically without integer overflow using leading-zero-trimmed spans.</item>
/// <item>Equal numeric values tie-break deterministically by raw digit token length (e.g., <c>1</c> before <c>01</c>).</item>
/// <item>Non-digit characters are compared case-insensitively using invariant culture, followed by ordinal tie-breaking on the raw inputs.</item>
/// </list>
/// </remarks>
public sealed class NaturalPageOrderComparer : INaturalPageOrderComparer
{
    /// <summary>
    /// Supported path separator characters used when splitting nested archive or folder paths.
    /// </summary>
    private static readonly char[] PathSeparators = ['/', '\\'];

    /// <inheritdoc />
    public int Compare(string? x, string? y)
    {
        if (ReferenceEquals(x, y))
        {
            return 0;
        }

        if (x is null)
        {
            return -1;
        }

        if (y is null)
        {
            return 1;
        }

        var leftSegments = x.Split(PathSeparators, StringSplitOptions.RemoveEmptyEntries);
        var rightSegments = y.Split(PathSeparators, StringSplitOptions.RemoveEmptyEntries);

        var minSegments = Math.Min(leftSegments.Length, rightSegments.Length);
        for (var index = 0; index < minSegments; index++)
        {
            var isLeftLeaf = index == leftSegments.Length - 1;
            var isRightLeaf = index == rightSegments.Length - 1;

            var segmentComparison = isLeftLeaf && isRightLeaf
                ? CompareFileNames(leftSegments[index], rightSegments[index])
                : CompareNaturalTokenSequence(leftSegments[index].AsSpan(), rightSegments[index].AsSpan());

            if (segmentComparison != 0)
            {
                return segmentComparison;
            }
        }

        var depthComparison = leftSegments.Length.CompareTo(rightSegments.Length);
        if (depthComparison != 0)
        {
            return depthComparison;
        }

        return string.CompareOrdinal(x, y);
    }

    /// <summary>
    /// Compares two leaf file names by evaluating their base stems naturally first, then their extensions.
    /// </summary>
    /// <param name="leftFileName">The left leaf file name.</param>
    /// <param name="rightFileName">The right leaf file name.</param>
    /// <returns>A signed integer indicating the relative ordering of the two file names.</returns>
    private static int CompareFileNames(string leftFileName, string rightFileName)
    {
        SplitNameAndExtension(leftFileName, out var leftStem, out var leftExtension);
        SplitNameAndExtension(rightFileName, out var rightStem, out var rightExtension);

        var stemComparison = CompareNaturalTokenSequence(leftStem, rightStem);
        if (stemComparison != 0)
        {
            return stemComparison;
        }

        var extensionComparison = CompareCaseInsensitiveInvariant(leftExtension, rightExtension);
        if (extensionComparison != 0)
        {
            return extensionComparison;
        }

        return string.CompareOrdinal(leftFileName, rightFileName);
    }

    /// <summary>
    /// Splits a file name into its base stem and extension spans without allocating intermediate strings.
    /// </summary>
    /// <param name="fileName">The file name to split.</param>
    /// <param name="stem">The resulting file name stem.</param>
    /// <param name="extension">The resulting file extension including the leading dot, or empty if none.</param>
    private static void SplitNameAndExtension(
        string fileName,
        out ReadOnlySpan<char> stem,
        out ReadOnlySpan<char> extension)
    {
        var span = fileName.AsSpan();
        var dotIndex = span.LastIndexOf('.');
        if (dotIndex <= 0 || dotIndex == span.Length - 1)
        {
            stem = span;
            extension = ReadOnlySpan<char>.Empty;
            return;
        }

        stem = span[..dotIndex];
        extension = span[dotIndex..];
    }

    /// <summary>
    /// Compares two text spans using natural numeric and invariant case-insensitive text ordering.
    /// </summary>
    /// <param name="left">The left character span.</param>
    /// <param name="right">The right character span.</param>
    /// <returns>A signed integer indicating the relative order of <paramref name="left"/> and <paramref name="right"/>.</returns>
    private static int CompareNaturalTokenSequence(ReadOnlySpan<char> left, ReadOnlySpan<char> right)
    {
        var i = 0;
        var j = 0;

        while (i < left.Length && j < right.Length)
        {
            var leftIsDigit = char.IsAsciiDigit(left[i]);
            var rightIsDigit = char.IsAsciiDigit(right[j]);

            if (leftIsDigit && rightIsDigit)
            {
                var startLeft = i;
                while (i < left.Length && char.IsAsciiDigit(left[i]))
                {
                    i++;
                }

                var startRight = j;
                while (j < right.Length && char.IsAsciiDigit(right[j]))
                {
                    j++;
                }

                var leftDigits = left[startLeft..i];
                var rightDigits = right[startRight..j];

                var trimmedLeft = leftDigits.TrimStart('0');
                var trimmedRight = rightDigits.TrimStart('0');

                var magnitudeComparison = trimmedLeft.Length.CompareTo(trimmedRight.Length);
                if (magnitudeComparison != 0)
                {
                    return magnitudeComparison;
                }

                var valueComparison = trimmedLeft.CompareTo(trimmedRight, StringComparison.Ordinal);
                if (valueComparison != 0)
                {
                    return valueComparison;
                }

                var rawLengthComparison = leftDigits.Length.CompareTo(rightDigits.Length);
                if (rawLengthComparison != 0)
                {
                    return rawLengthComparison;
                }

                continue;
            }

            var leftChar = char.ToUpper(left[i], CultureInfo.InvariantCulture);
            var rightChar = char.ToUpper(right[j], CultureInfo.InvariantCulture);
            if (leftChar != rightChar)
            {
                return leftChar.CompareTo(rightChar);
            }

            i++;
            j++;
        }

        var remainingComparison = (left.Length - i).CompareTo(right.Length - j);
        if (remainingComparison != 0)
        {
            return remainingComparison;
        }

        return left.CompareTo(right, StringComparison.Ordinal);
    }

    /// <summary>
    /// Compares two spans case-insensitively using invariant culture, falling back to ordinal comparison for deterministic tie-breaking.
    /// </summary>
    /// <param name="left">The left span.</param>
    /// <param name="right">The right span.</param>
    /// <returns>A signed integer indicating the relative order.</returns>
    private static int CompareCaseInsensitiveInvariant(ReadOnlySpan<char> left, ReadOnlySpan<char> right)
    {
        var minLength = Math.Min(left.Length, right.Length);
        for (var index = 0; index < minLength; index++)
        {
            var leftChar = char.ToUpper(left[index], CultureInfo.InvariantCulture);
            var rightChar = char.ToUpper(right[index], CultureInfo.InvariantCulture);
            if (leftChar != rightChar)
            {
                return leftChar.CompareTo(rightChar);
            }
        }

        var lengthComparison = left.Length.CompareTo(right.Length);
        if (lengthComparison != 0)
        {
            return lengthComparison;
        }

        return left.CompareTo(right, StringComparison.Ordinal);
    }
}
