using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace CAP.Avalonia.Controls.FdtdRun;

/// <summary>
/// Sticky action strip under the inspector of both component windows: run status, the inline
/// cloud-credit confirmation, progress with Cancel, and Check setup / Run with the solver choice
/// of a <c>FdtdRunViewModel</c>.
/// </summary>
public partial class FdtdRunActionBar : UserControl
{
    /// <summary>Creates the action bar.</summary>
    public FdtdRunActionBar() => AvaloniaXamlLoader.Load(this);
}
