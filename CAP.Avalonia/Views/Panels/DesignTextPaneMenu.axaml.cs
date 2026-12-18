using Avalonia.Controls;

namespace CAP.Avalonia.Views.Panels;

/// <summary>
/// Context menu of the code pane (right-click on its splitter or header): close, full screen,
/// open in a separate window or dock back. Its data context is the pane's view model.
/// </summary>
public partial class DesignTextPaneMenu : ContextMenu
{
    /// <summary>Creates the menu.</summary>
    public DesignTextPaneMenu()
    {
        InitializeComponent();
    }

    /// <inheritdoc/>
    protected override Type StyleKeyOverride => typeof(ContextMenu);
}
