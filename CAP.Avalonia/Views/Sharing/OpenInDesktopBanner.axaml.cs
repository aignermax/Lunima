using Avalonia.Controls;
using CAP.Avalonia.ViewModels.Sharing;

namespace CAP.Avalonia.Views.Sharing;

/// <summary>
/// Canvas banner on a design opened from a share link: "running in your browser — open it in
/// Lunima Desktop". Its button shows the handoff states in a flyout.
/// </summary>
public partial class OpenInDesktopBanner : UserControl
{
    private OpenInDesktopViewModel? _model;

    /// <summary>Creates the banner.</summary>
    public OpenInDesktopBanner()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Track(DataContext as OpenInDesktopViewModel);
    }

    private void Track(OpenInDesktopViewModel? model)
    {
        if (_model != null)
            _model.CloseRequested -= HideFlyout;
        _model = model;
        if (_model != null)
            _model.CloseRequested += HideFlyout;
    }

    private void HideFlyout() => OpenButton.Flyout?.Hide();
}
