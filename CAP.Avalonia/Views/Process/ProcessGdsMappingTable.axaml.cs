using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace CAP.Avalonia.Views.Process;

/// <summary>The GDS layer numbers of the process, for export. DataContext is a <c>ProcessManagementViewModel</c>.</summary>
public partial class ProcessGdsMappingTable : UserControl
{
    /// <summary>Initialises the table.</summary>
    public ProcessGdsMappingTable() => AvaloniaXamlLoader.Load(this);
}
