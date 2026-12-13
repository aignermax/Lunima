using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace CAP.Avalonia.Views.Process;

/// <summary>Cross-sections, companion bands and materials as tables. DataContext is a <c>ProcessManagementViewModel</c>.</summary>
public partial class ProcessValueTables : UserControl
{
    /// <summary>Initialises the tables.</summary>
    public ProcessValueTables() => AvaloniaXamlLoader.Load(this);
}
