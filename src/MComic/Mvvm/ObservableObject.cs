using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace MComic.Mvvm;

/// <summary>
/// Provides a base implementation of <see cref="INotifyPropertyChanged"/> for presentation models and ViewModels.
/// </summary>
public abstract class ObservableObject : INotifyPropertyChanged
{
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>
    /// Updates the backing field when the new value differs from the current value and raises <see cref="PropertyChanged"/>.
    /// </summary>
    /// <typeparam name="T">The property value type.</typeparam>
    /// <param name="field">A reference to the backing field.</param>
    /// <param name="value">The new property value.</param>
    /// <param name="propertyName">The name of the changed property, supplied automatically by the compiler.</param>
    /// <returns><see langword="true"/> if the value changed; otherwise, <see langword="false"/>.</returns>
    protected bool SetProperty<T>(
        ref T field,
        T value,
        [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    /// <summary>
    /// Raises the <see cref="PropertyChanged"/> event for the specified property name.
    /// </summary>
    /// <param name="propertyName">The name of the changed property, or <see langword="null"/> for all properties.</param>
    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
