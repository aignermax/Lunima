using CAP.Avalonia.Services;
using CAP.Avalonia.Services.Localization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CAP.Avalonia.ViewModels.Shell.DesktopOnly;

/// <summary>
/// The prompt shown in the web app when a feature needs the desktop app: it names the feature and
/// offers to open the design in an installed Lunima Desktop, or to download Lunima and the design,
/// so the work continues locally.
/// </summary>
public partial class DesktopOnlyFeatureViewModel : ObservableObject
{
    /// <summary>Where the desktop app is downloaded: the latest release of every platform.</summary>
    public const string DownloadUrl = "https://github.com/aignermax/Lunima/releases/latest";

    private readonly IUrlLauncher _urls;
    private readonly Func<Task>? _downloadDesign;
    private readonly Action? _openInDesktop;

    /// <summary>Creates the prompt for <paramref name="featureName"/>.</summary>
    /// <param name="featureName">The localized feature name shown in the message.</param>
    /// <param name="urls">Opens the download page.</param>
    /// <param name="downloadDesign">Saves the current design as a download; <c>null</c> hides the option.</param>
    /// <param name="openInDesktop">Hands the design to an installed Lunima Desktop; <c>null</c> hides the option.</param>
    public DesktopOnlyFeatureViewModel(string featureName, IUrlLauncher urls, Func<Task>? downloadDesign, Action? openInDesktop = null)
    {
        FeatureName = featureName;
        _urls = urls;
        _downloadDesign = downloadDesign;
        _openInDesktop = openInDesktop;
    }

    /// <summary>Raised when the prompt should close.</summary>
    public event Action? CloseRequested;

    /// <summary>The feature that needs the desktop app.</summary>
    public string FeatureName { get; }

    /// <summary>The explanation, naming the feature.</summary>
    public string Message => string.Format(
        LocalizationService.Instance.Translate(CanOpenInDesktop ? "DesktopOnly.MessageOpenInDesktop" : "DesktopOnly.Message"), FeatureName);

    /// <summary>Whether the current design can be downloaded from here (when it cannot be handed over directly).</summary>
    public bool CanDownloadDesign => _downloadDesign != null && _openInDesktop == null;

    /// <summary>Whether the design can be handed to an installed Lunima Desktop: then that is the primary action.</summary>
    public bool CanOpenInDesktop => _openInDesktop != null;

    /// <summary>Hands the design to Lunima Desktop; the prompt then shows how that went.</summary>
    [RelayCommand]
    private void OpenInDesktop() => _openInDesktop?.Invoke();

    /// <summary>Opens the desktop app's download page.</summary>
    [RelayCommand]
    private void DownloadApp() => _urls.Open(DownloadUrl);

    /// <summary>Closes the prompt and saves the current design as a <c>.lun</c> download.</summary>
    [RelayCommand]
    private async Task DownloadDesign()
    {
        CloseRequested?.Invoke();
        if (_downloadDesign != null)
            await _downloadDesign();
    }

    /// <summary>Closes the prompt.</summary>
    [RelayCommand]
    private void Close() => CloseRequested?.Invoke();
}
