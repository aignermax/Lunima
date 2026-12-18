using Avalonia.Controls;

namespace CAP.Avalonia.Views;

/// <summary>
/// Top-level window the code pane moves into ("Open in separate window"). Closing it docks the
/// pane back beside the canvas.
/// </summary>
public partial class DesignTextPaneWindow : Window
{
    /// <summary>Creates the window.</summary>
    public DesignTextPaneWindow()
    {
        InitializeComponent();
    }

    /// <summary>The host the pane's panel is moved into.</summary>
    public Border Host => PaneHost;
}
