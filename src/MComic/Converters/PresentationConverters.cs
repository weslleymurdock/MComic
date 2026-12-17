using System.Globalization;

namespace MComic.Converters;

/// <summary>
/// Converts a non-empty <see cref="byte"/> array into a MAUI <see cref="ImageSource"/> without retaining external file streams.
/// </summary>
public sealed class BytesToImageSourceConverter : IValueConverter
{
    /// <inheritdoc />
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not byte[] { Length: > 0 } bytes)
        {
            return null;
        }

        return ImageSource.FromStream(() => new MemoryStream(bytes, writable: false));
    }

    /// <inheritdoc />
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotSupportedException("One-way conversion only.");
    }
}

/// <summary>
/// Negates a boolean value for XAML visibility and state bindings.
/// </summary>
public sealed class InvertedBoolConverter : IValueConverter
{
    /// <inheritdoc />
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return value is bool flag ? !flag : true;
    }

    /// <inheritdoc />
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return value is bool flag ? !flag : false;
    }
}

/// <summary>
/// Converts a string value to <see langword="true"/> when non-empty, and <see langword="false"/> otherwise.
/// </summary>
public sealed class IsNotNullOrEmptyConverter : IValueConverter
{
    /// <inheritdoc />
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return value is string text && !string.IsNullOrWhiteSpace(text);
    }

    /// <inheritdoc />
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotSupportedException("One-way conversion only.");
    }
}

/// <summary>
/// Converts a positive numeric count to <see langword="true"/> and zero or less to <see langword="false"/>.
/// </summary>
public sealed class IsGreaterThanZeroConverter : IValueConverter
{
    /// <inheritdoc />
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return value switch
        {
            int intValue => intValue > 0,
            long longValue => longValue > 0,
            double doubleValue => doubleValue > 0.0,
            _ => false,
        };
    }

    /// <inheritdoc />
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotSupportedException("One-way conversion only.");
    }
}
