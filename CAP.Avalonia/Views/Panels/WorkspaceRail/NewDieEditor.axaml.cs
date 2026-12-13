using Avalonia.Controls;
using Avalonia.Interactivity;

namespace CAP.Avalonia.Views.Panels.WorkspaceRail;

/// <summary>Shared process and size inputs for creating an undoable chiplet.</summary>
public partial class NewDieEditor : UserControl
{
    /// <summary>Initializes the inputs.</summary>
    public NewDieEditor() => InitializeComponent();

    /// <summary>Requests closing the hosting flyout after the create command runs.</summary>
    public event EventHandler<RoutedEventArgs>? Created;

    private void Create_Click(object? sender, RoutedEventArgs e) => Created?.Invoke(this, e);
}
