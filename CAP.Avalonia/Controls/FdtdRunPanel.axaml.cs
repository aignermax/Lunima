using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace CAP.Avalonia.Controls;

/// <summary>Shared FDTD mode, estimate, progress, cancellation and field view.</summary>
public partial class FdtdRunPanel : UserControl
{
    /// <summary>Creates the run surface hosted by instance settings and the definition editor.</summary>
    public FdtdRunPanel() => AvaloniaXamlLoader.Load(this);
}
