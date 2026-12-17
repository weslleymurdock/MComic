using System.Windows.Input;

namespace MComic.Mvvm;

/// <summary>
/// Represents a synchronous command delegating execution and availability checks to supplied callbacks.
/// </summary>
/// <param name="execute">The delegate invoked when the command executes.</param>
/// <param name="canExecute">An optional predicate determining whether the command can currently execute.</param>
public sealed class RelayCommand(
    Action execute,
    Func<bool>? canExecute = null) : ICommand
{
    /// <summary>
    /// The execution delegate.
    /// </summary>
    private readonly Action _execute = execute ?? throw new ArgumentNullException(nameof(execute));

    /// <inheritdoc />
    public event EventHandler? CanExecuteChanged;

    /// <inheritdoc />
    public bool CanExecute(object? parameter)
    {
        return canExecute?.Invoke() ?? true;
    }

    /// <inheritdoc />
    public void Execute(object? parameter)
    {
        if (!CanExecute(parameter))
        {
            return;
        }

        _execute();
    }

    /// <summary>
    /// Notifies listeners that the command's execution availability has changed.
    /// </summary>
    public void RaiseCanExecuteChanged()
    {
        CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }
}

/// <summary>
/// Represents a strongly typed synchronous command delegating execution and availability checks to supplied callbacks.
/// </summary>
/// <typeparam name="T">The expected command parameter type.</typeparam>
/// <param name="execute">The delegate invoked when the command executes.</param>
/// <param name="canExecute">An optional predicate determining whether the command can currently execute.</param>
public sealed class RelayCommand<T>(
    Action<T?> execute,
    Func<T?, bool>? canExecute = null) : ICommand
{
    /// <summary>
    /// The execution delegate.
    /// </summary>
    private readonly Action<T?> _execute = execute ?? throw new ArgumentNullException(nameof(execute));

    /// <inheritdoc />
    public event EventHandler? CanExecuteChanged;

    /// <inheritdoc />
    public bool CanExecute(object? parameter)
    {
        if (parameter is null && typeof(T).IsValueType && Nullable.GetUnderlyingType(typeof(T)) is null)
        {
            return false;
        }

        var typed = parameter is T value ? value : default;
        return canExecute?.Invoke(typed) ?? true;
    }

    /// <inheritdoc />
    public void Execute(object? parameter)
    {
        if (!CanExecute(parameter))
        {
            return;
        }

        var typed = parameter is T value ? value : default;
        _execute(typed);
    }

    /// <summary>
    /// Notifies listeners that the command's execution availability has changed.
    /// </summary>
    public void RaiseCanExecuteChanged()
    {
        CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }
}
