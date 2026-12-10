using Avalonia.Controls;

namespace CAP.Avalonia.Views.Shell.DesktopOnly;

/// <summary>The "only in the desktop app" prompt; see <see cref="ViewModels.Shell.DesktopOnly.DesktopOnlyFeatureViewModel"/>.</summary>
public partial class DesktopOnlyFeatureView : UserControl
{
    /// <summary>Creates the view.</summary>
    public DesktopOnlyFeatureView() => InitializeComponent();

    /// <summary>The primary button, focused when the prompt opens.</summary>
    internal Button DefaultButton => OpenInDesktopButton.IsVisible ? OpenInDesktopButton : DownloadAppButton;

    /// <summary>Replaces the prompt with the handoff states shown by <paramref name="card"/>.</summary>
    internal void ShowHandoff(Control card)
    {
        PromptPanel.IsVisible = false;
        HandoffHost.Content = card;
        HandoffHost.IsVisible = true;
    }
}
