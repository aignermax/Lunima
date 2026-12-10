using Avalonia.Controls;

namespace CAP.Avalonia.Views.Sharing;

/// <summary>
/// The "Open in Lunima Desktop" states (opening, opened, get the app, failed), shown in the toolbar
/// and banner flyouts and inside the "only in the desktop app" prompt.
/// </summary>
public partial class OpenInDesktopCard : UserControl
{
    /// <summary>Creates the card.</summary>
    public OpenInDesktopCard() => InitializeComponent();
}
