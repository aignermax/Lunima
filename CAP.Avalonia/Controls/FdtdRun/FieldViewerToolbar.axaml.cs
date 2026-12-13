using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace CAP.Avalonia.Controls.FdtdRun;

/// <summary>Floating display toolbar of the light-field viewer (heat map / animation, wavelength, setup overlay).</summary>
public partial class FieldViewerToolbar : UserControl
{
    /// <summary>Creates the toolbar.</summary>
    public FieldViewerToolbar() => AvaloniaXamlLoader.Load(this);
}
