using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace CAP.Avalonia.Controls.FdtdRun;

/// <summary>
/// Shared results pane of both component windows: the zoomable light field or setup preview,
/// the 3D tab of 3D results, an empty state before the first run and the result notes.
/// </summary>
public partial class FdtdResultsViewer : UserControl
{
    /// <summary>Creates the viewer.</summary>
    public FdtdResultsViewer() => AvaloniaXamlLoader.Load(this);
}
