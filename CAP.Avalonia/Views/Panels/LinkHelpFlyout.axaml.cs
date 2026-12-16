using Avalonia.Controls;

namespace CAP.Avalonia.Views.Panels;

/// <summary>
/// Plain-language explainer for the Link tab: an animated power staircase from the laser to
/// the detector and short sections on margin, BER and energy per bit. Opened from the tab's
/// "?" button (same pattern as <see cref="EyeHelpFlyout"/>).
/// </summary>
public partial class LinkHelpFlyout : UserControl
{
    /// <summary>Initializes the flyout content.</summary>
    public LinkHelpFlyout()
    {
        InitializeComponent();
    }
}
