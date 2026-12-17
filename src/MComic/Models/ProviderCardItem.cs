using MComic.Application.Abstractions.Providers;
using MComic.Mvvm;
using MComic.Services.Localization;

namespace MComic.Models;

/// <summary>
/// Observable presentation item representing a registered content provider, its availability,
/// capabilities, configuration status, and optional non-sensitive default public link.
/// </summary>
public sealed class ProviderCardItem : ObservableObject
{
    /// <summary>
    /// Backing field for <see cref="IsEnabled"/>.
    /// </summary>
    private bool _isEnabled;

    /// <summary>
    /// Backing field for <see cref="IsSelected"/>.
    /// </summary>
    private bool _isSelected;

    /// <summary>
    /// Backing field for <see cref="PublicLinkInput"/>.
    /// </summary>
    private string _publicLinkInput;

    /// <summary>
    /// Backing field for <see cref="ValidationError"/>.
    /// </summary>
    private string? _validationError;

    /// <summary>
    /// Backing field for <see cref="AvailabilityLabel"/>.
    /// </summary>
    private string _availabilityLabel = string.Empty;

    /// <summary>
    /// Backing field for <see cref="ConfigurationStatusLabel"/>.
    /// </summary>
    private string _configurationStatusLabel = string.Empty;

    /// <summary>
    /// Backing field for <see cref="CapabilitiesSummary"/>.
    /// </summary>
    private string _capabilitiesSummary = string.Empty;

    /// <summary>
    /// Initializes a new <see cref="ProviderCardItem"/> from a <see cref="ComicProviderDescriptor"/>.
    /// </summary>
    /// <param name="descriptor">The provider descriptor.</param>
    /// <param name="localization">The localization service used to format status and capability labels.</param>
    public ProviderCardItem(ComicProviderDescriptor descriptor, ILocalizationService localization)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        ArgumentNullException.ThrowIfNull(localization);

        ProviderId = descriptor.ProviderId;
        DisplayName = descriptor.DisplayName;
        Capabilities = descriptor.Capabilities;
        IsConfigured = descriptor.IsConfigured;
        RequiresConfigurationNotice = descriptor.RequiresConfigurationNotice;
        _isEnabled = descriptor.IsEnabled;
        _publicLinkInput = descriptor.DefaultPublicLink ?? string.Empty;

        RefreshLocalizedText(localization);
    }

    /// <summary>
    /// Gets the unique provider identifier.
    /// </summary>
    public string ProviderId { get; }

    /// <summary>
    /// Gets the provider display name.
    /// </summary>
    public string DisplayName { get; }

    /// <summary>
    /// Gets the capabilities declared by this provider.
    /// </summary>
    public ComicProviderCapabilities Capabilities { get; }

    /// <summary>
    /// Gets a value indicating whether external configuration (such as an API key) is present.
    /// </summary>
    public bool IsConfigured { get; }

    /// <summary>
    /// Gets a value indicating whether this provider requires an API key that has not been configured.
    /// </summary>
    public bool RequiresConfigurationNotice { get; }

    /// <summary>
    /// Gets a value indicating whether the user can configure a default public link for this provider.
    /// </summary>
    public bool CanConfigurePublicLink => Capabilities.HasFlag(ComicProviderCapabilities.ConfigurablePublicLink);

    /// <summary>
    /// Gets or sets a value indicating whether this provider is currently enabled.
    /// </summary>
    public bool IsEnabled
    {
        get => _isEnabled;
        set
        {
            if (SetProperty(ref _isEnabled, value))
            {
                OnPropertyChanged(nameof(IsAvailable));
            }
        }
    }

    /// <summary>
    /// Gets a value indicating whether this provider is both enabled and properly configured.
    /// </summary>
    public bool IsAvailable => _isEnabled && IsConfigured;

    /// <summary>
    /// Gets or sets a value indicating whether this provider is currently selected in Discover.
    /// </summary>
    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    /// <summary>
    /// Gets or sets the editable non-sensitive default public link input.
    /// </summary>
    public string PublicLinkInput
    {
        get => _publicLinkInput;
        set
        {
            if (SetProperty(ref _publicLinkInput, value ?? string.Empty))
            {
                ValidationError = null;
            }
        }
    }

    /// <summary>
    /// Gets or sets the localized validation error for <see cref="PublicLinkInput"/>, if any.
    /// </summary>
    public string? ValidationError
    {
        get => _validationError;
        set
        {
            if (SetProperty(ref _validationError, value))
            {
                OnPropertyChanged(nameof(HasValidationError));
            }
        }
    }

    /// <summary>
    /// Gets a value indicating whether <see cref="ValidationError"/> is non-empty.
    /// </summary>
    public bool HasValidationError => !string.IsNullOrWhiteSpace(_validationError);

    /// <summary>
    /// Gets the localized availability badge text.
    /// </summary>
    public string AvailabilityLabel
    {
        get => _availabilityLabel;
        private set => SetProperty(ref _availabilityLabel, value);
    }

    /// <summary>
    /// Gets the localized configuration status description.
    /// </summary>
    public string ConfigurationStatusLabel
    {
        get => _configurationStatusLabel;
        private set => SetProperty(ref _configurationStatusLabel, value);
    }

    /// <summary>
    /// Gets the localized summary of capabilities supported by this provider.
    /// </summary>
    public string CapabilitiesSummary
    {
        get => _capabilitiesSummary;
        private set => SetProperty(ref _capabilitiesSummary, value);
    }

    /// <summary>
    /// Refreshes all localized display strings for this provider card.
    /// </summary>
    /// <param name="localization">The localization service.</param>
    public void RefreshLocalizedText(ILocalizationService localization)
    {
        ArgumentNullException.ThrowIfNull(localization);

        AvailabilityLabel = !_isEnabled
            ? localization.GetString("Settings_ProviderStatusDisabled")
            : IsConfigured
                ? localization.GetString("Settings_ProviderStatusAvailable")
                : localization.GetString("Settings_ProviderStatusNeedsConfig");

        ConfigurationStatusLabel = IsConfigured
            ? localization.GetString("Settings_ProviderConfigReady")
            : RequiresConfigurationNotice
                ? localization.GetString("Settings_ProviderConfigMissingApiKey")
                : localization.GetString("Settings_ProviderStatusNeedsConfig");

        var capabilityNames = new List<string>();
        if (Capabilities.HasFlag(ComicProviderCapabilities.PublicFolderDiscovery))
        {
            capabilityNames.Add(localization.GetString("Settings_ProviderCapFolders"));
        }

        if (Capabilities.HasFlag(ComicProviderCapabilities.DirectFileDiscovery))
        {
            capabilityNames.Add(localization.GetString("Settings_ProviderCapDirectFiles"));
        }

        if (Capabilities.HasFlag(ComicProviderCapabilities.MetadataRetrieval))
        {
            capabilityNames.Add(localization.GetString("Settings_ProviderCapMetadata"));
        }

        if (Capabilities.HasFlag(ComicProviderCapabilities.ContentStreaming))
        {
            capabilityNames.Add(localization.GetString("Settings_ProviderCapStreaming"));
        }

        if (Capabilities.HasFlag(ComicProviderCapabilities.OfflineDownload))
        {
            capabilityNames.Add(localization.GetString("Settings_ProviderCapOffline"));
        }

        CapabilitiesSummary = capabilityNames.Count == 0
            ? string.Empty
            : localization.Format("Settings_ProviderCapabilitiesLabel", string.Join(" • ", capabilityNames));
    }
}
