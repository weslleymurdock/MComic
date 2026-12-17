using MComic.Application.Exceptions;
using MComic.Services.Localization;

namespace MComic.Mvvm;

/// <summary>
/// Provides shared presentation state, localization access, and error mapping for ViewModels.
/// </summary>
/// <param name="localization">The localization service supplying localized UI strings.</param>
public abstract class ViewModelBase(ILocalizationService localization) : ObservableObject
{
    /// <summary>
    /// Backing field for <see cref="IsBusy"/>.
    /// </summary>
    private bool _isBusy;

    /// <summary>
    /// Backing field for <see cref="ErrorMessage"/>.
    /// </summary>
    private string? _errorMessage;

    /// <summary>
    /// Gets the localization service for binding localized strings in XAML (<c>Strings[Key]</c>).
    /// </summary>
    public ILocalizationService Strings { get; } = localization ?? throw new ArgumentNullException(nameof(localization));

    /// <summary>
    /// Gets or sets a value indicating whether an asynchronous operation is in progress.
    /// </summary>
    public bool IsBusy
    {
        get => _isBusy;
        protected set
        {
            if (SetProperty(ref _isBusy, value))
            {
                OnPropertyChanged(nameof(IsNotBusy));
            }
        }
    }

    /// <summary>
    /// Gets a value indicating whether no asynchronous operation is currently running.
    /// </summary>
    public bool IsNotBusy => !_isBusy;

    /// <summary>
    /// Gets or sets the current localized error message, or <see langword="null"/> when no error is active.
    /// </summary>
    public string? ErrorMessage
    {
        get => _errorMessage;
        protected set
        {
            if (SetProperty(ref _errorMessage, value))
            {
                OnPropertyChanged(nameof(HasError));
            }
        }
    }

    /// <summary>
    /// Gets a value indicating whether an error message is currently displayed.
    /// </summary>
    public bool HasError => !string.IsNullOrWhiteSpace(_errorMessage);

    /// <summary>
    /// Clears any active error message.
    /// </summary>
    protected void ClearError()
    {
        ErrorMessage = null;
    }

    /// <summary>
    /// Maps an exception into a user-friendly localized error message without exposing technical internals.
    /// </summary>
    /// <param name="exception">The exception to map.</param>
    /// <returns>A localized user-facing error message.</returns>
    protected string MapExceptionToMessage(Exception exception)
    {
        return exception switch
        {
            ValidationException => Strings.GetString("Common_ErrorValidation"),
            NotFoundException => Strings.GetString("Common_ErrorNotFound"),
            ProviderAccessException => Strings.GetString("Common_ErrorProviderAccess"),
            _ => Strings.GetString("Common_ErrorUnexpected"),
        };
    }
}
