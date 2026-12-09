using CAP.Avalonia.Services;
using CAP.Avalonia.Services.Localization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CAP.Avalonia.ViewModels.Shell.DesktopOnly;

/// <summary>
/// The prompt shown in the web app when a feature needs the desktop app: it names the feature and
/// offers the download of Lunima and of the current design, so the work continues locally.
/// </summary>
public partial class DesktopOnlyFeatureViewModel : ObservableObject
{
    /// <summary>Where the desktop app is downloaded: the latest release of every platform.</summary>
    public const string DownloadUrl = "https://github.com/aignermax/Lunima/releases/latest";

    private readonly IUrlLauncher _urls;
    private readonly Func<Task>? _downloadDesign;

    /// <summary>Creates the prompt for <paramref name="featureName"/>.</summary>
    /// <param name="featureName">The localized feature name shown in the message.</param>
    /// <param name="urls">Opens the download page.</param>
    /// <param name="downloadDesign">Saves the current design as a download; <c>null</c> hides the option.</param>
    public DesktopOnlyFeatureViewModel(string featureName, IUrlLauncher urls, Func<Task>? downloadDesign)
    {
        FeatureName = featureName;
        _urls = urls;
        _downloadDesign = downloadDesign;
    }

    /// <summary>Raised when the prompt should close.</summary>
    public event Action? CloseRequested;

    /// <summary>The feature that needs the desktop app.</summary>
    public string FeatureName { get; }

    /// <summary>The explanation, naming the feature.</summary>
    public string Message => string.Format(LocalizationService.Instance.Translate("DesktopOnly.Message"), FeatureName);

    /// <summary>Whether the current design can be downloaded from here.</summary>
    public bool CanDownloadDesign => _downloadDesign != null;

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
