using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace CAP.Avalonia.Controls.FdtdRun;

/// <summary>
/// Shared "FDTD simulation" card of both component windows: solver, 2D/3D mode, run metrics and
/// availability callouts of a <c>FdtdRunViewModel</c>. Its actions live in <see cref="FdtdRunActionBar"/>.
/// </summary>
public partial class FdtdSimulationCard : UserControl
{
    /// <summary>Creates the card.</summary>
    public FdtdSimulationCard() => AvaloniaXamlLoader.Load(this);
}
