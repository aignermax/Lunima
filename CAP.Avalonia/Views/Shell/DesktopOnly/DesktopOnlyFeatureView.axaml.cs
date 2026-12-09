using Avalonia.Controls;

namespace CAP.Avalonia.Views.Shell.DesktopOnly;

/// <summary>The "only in the desktop app" prompt; see <see cref="ViewModels.Shell.DesktopOnly.DesktopOnlyFeatureViewModel"/>.</summary>
public partial class DesktopOnlyFeatureView : UserControl
{
    /// <summary>Creates the view.</summary>
    public DesktopOnlyFeatureView() => InitializeComponent();

    /// <summary>The primary button, focused when the prompt opens.</summary>
    internal Button DefaultButton => DownloadAppButton;
}
