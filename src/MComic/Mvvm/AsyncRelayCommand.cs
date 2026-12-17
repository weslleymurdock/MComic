using System.Windows.Input;

namespace MComic.Mvvm;

/// <summary>
/// Represents an asynchronous command with re-entrancy protection and cancellation support.
/// </summary>
/// <param name="execute">The asynchronous delegate invoked when the command executes.</param>
/// <param name="canExecute">An optional predicate determining whether the command can currently execute.</param>
/// <param name="allowConcurrentExecution">Whether overlapping invocations are allowed.</param>
public sealed class AsyncRelayCommand(
    Func<CancellationToken, Task> execute,
    Func<bool>? canExecute = null,
    bool allowConcurrentExecution = false) : ICommand
{
    /// <summary>
    /// The asynchronous execution delegate.
    /// </summary>
    private readonly Func<CancellationToken, Task> _execute = execute ?? throw new ArgumentNullException(nameof(execute));

    /// <summary>
    /// Tracks the number of active executions.
    /// </summary>
    private int _runningCount;

    /// <inheritdoc />
    public event EventHandler? CanExecuteChanged;

    /// <summary>
    /// Gets a value indicating whether the command is currently executing.
    /// </summary>
    public bool IsRunning => Volatile.Read(ref _runningCount) > 0;

    /// <inheritdoc />
    public bool CanExecute(object? parameter)
    {
        if (!allowConcurrentExecution && IsRunning)
        {
            return false;
        }

        return canExecute?.Invoke() ?? true;
    }

    /// <inheritdoc />
    public async void Execute(object? parameter)
    {
        try
        {
            await ExecuteAsync(CancellationToken.None);
        }
        catch (OperationCanceledException)
        {
            // Expected cancellation path for UI-triggered asynchronous commands.
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Unhandled AsyncRelayCommand error: {ex.Message}");
        }
    }

    /// <summary>
    /// Executes the command asynchronously and awaits its completion.
    /// </summary>
    /// <param name="cancellationToken">The token used to cancel the execution.</param>
    /// <returns>A task representing the asynchronous command execution.</returns>
    public async Task ExecuteAsync(CancellationToken cancellationToken = default)
    {
        if (!CanExecute(null))
        {
            return;
        }

        Interlocked.Increment(ref _runningCount);
        RaiseCanExecuteChanged();
        try
        {
            await _execute(cancellationToken);
        }
        finally
        {
            Interlocked.Decrement(ref _runningCount);
            RaiseCanExecuteChanged();
        }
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
/// Represents a strongly typed asynchronous command with re-entrancy protection and cancellation support.
/// </summary>
/// <typeparam name="T">The expected command parameter type.</typeparam>
/// <param name="execute">The asynchronous delegate invoked when the command executes.</param>
/// <param name="canExecute">An optional predicate determining whether the command can currently execute.</param>
/// <param name="allowConcurrentExecution">Whether overlapping invocations are allowed.</param>
public sealed class AsyncRelayCommand<T>(
    Func<T?, CancellationToken, Task> execute,
    Func<T?, bool>? canExecute = null,
    bool allowConcurrentExecution = false) : ICommand
{
    /// <summary>
    /// The asynchronous execution delegate.
    /// </summary>
    private readonly Func<T?, CancellationToken, Task> _execute = execute ?? throw new ArgumentNullException(nameof(execute));

    /// <summary>
    /// Tracks the number of active executions.
    /// </summary>
    private int _runningCount;

    /// <inheritdoc />
    public event EventHandler? CanExecuteChanged;

    /// <summary>
    /// Gets a value indicating whether the command is currently executing.
    /// </summary>
    public bool IsRunning => Volatile.Read(ref _runningCount) > 0;

    /// <inheritdoc />
    public bool CanExecute(object? parameter)
    {
        if (!allowConcurrentExecution && IsRunning)
        {
            return false;
        }

        if (parameter is null && typeof(T).IsValueType && Nullable.GetUnderlyingType(typeof(T)) is null)
        {
            return false;
        }

        var typed = parameter is T value ? value : default;
        return canExecute?.Invoke(typed) ?? true;
    }

    /// <inheritdoc />
    public async void Execute(object? parameter)
    {
        try
        {
            var typed = parameter is T value ? value : default;
            await ExecuteAsync(typed, CancellationToken.None);
        }
        catch (OperationCanceledException)
        {
            // Expected cancellation path for UI-triggered asynchronous commands.
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Unhandled AsyncRelayCommand<T> error: {ex.Message}");
        }
    }

    /// <summary>
    /// Executes the command asynchronously with the specified parameter and awaits its completion.
    /// </summary>
    /// <param name="parameter">The typed command parameter.</param>
    /// <param name="cancellationToken">The token used to cancel the execution.</param>
    /// <returns>A task representing the asynchronous command execution.</returns>
    public async Task ExecuteAsync(T? parameter, CancellationToken cancellationToken = default)
    {
        if (!CanExecute(parameter))
        {
            return;
        }

        Interlocked.Increment(ref _runningCount);
        RaiseCanExecuteChanged();
        try
        {
            await _execute(parameter, cancellationToken);
        }
        finally
        {
            Interlocked.Decrement(ref _runningCount);
            RaiseCanExecuteChanged();
        }
    }

    /// <summary>
    /// Notifies listeners that the command's execution availability has changed.
    /// </summary>
    public void RaiseCanExecuteChanged()
    {
        CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }
}
