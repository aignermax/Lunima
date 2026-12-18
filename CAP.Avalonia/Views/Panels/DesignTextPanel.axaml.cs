using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using CAP.Avalonia.ViewModels.DesignText;

namespace CAP.Avalonia.Views.Panels;

/// <summary>
/// The code pane beside the canvas: editable design text and read-only gdsfactory / Nazca
/// scripts. Ctrl+Enter applies the design text and Esc leaves full screen; both are caught on the
/// tunnel route because the editor would otherwise handle the key first.
/// </summary>
public partial class DesignTextPanel : UserControl
{
    /// <summary>Creates the panel.</summary>
    public DesignTextPanel()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
    }

    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        // Esc leaves full screen even while the editor has focus (it would otherwise keep the key).
        if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None
            && DataContext is DesignTextPaneViewModel { IsFullScreen: true } fullScreen)
        {
            e.Handled = fullScreen.ExitFullScreen();
            return;
        }
        if (e.Key != Key.Enter || !e.KeyModifiers.HasFlag(KeyModifiers.Control)
            || DataContext is not DesignTextPaneViewModel { SelectedTabIndex: DesignTextPaneViewModel.YamlTab } pane)
            return;
        pane.Apply();
        e.Handled = true;
    }
}
