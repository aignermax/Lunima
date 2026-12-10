using CAP.Avalonia.Services.Localization;

namespace CAP.Avalonia.ViewModels.Settings.DesktopIntegration;

/// <summary>Settings page "Links and files": which Lunima opens lunima:// links and .lun files.</summary>
public class DesktopIntegrationSettingsPage : LocalizedSettingsPage
{
    /// <inheritdoc/>
    public override string Icon => "Icon.Link";

    /// <inheritdoc/>
    public override object ViewModel { get; }

    /// <summary>Initializes a new instance of <see cref="DesktopIntegrationSettingsPage"/>.</summary>
    public DesktopIntegrationSettingsPage(DesktopIntegrationSettingsViewModel viewModel, LocalizationService localization)
        : base("Settings.Section.DesktopIntegration", localization)
    {
        ViewModel = viewModel;
    }
}
