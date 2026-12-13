using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace CAP.Avalonia.Views.Process;

/// <summary>The cut-away wafer with its legend and the two top-view insets. DataContext is a <c>ProcessCutAwayViewModel</c>.</summary>
public partial class ProcessCutAwayPane : UserControl
{
    /// <summary>Initialises the pane.</summary>
    public ProcessCutAwayPane() => AvaloniaXamlLoader.Load(this);
}
