using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using CAP.Avalonia.ViewModels.Process.CutAway;

namespace CAP.Avalonia.Views.Process;

/// <summary>
/// The inspector and the parts list of the process window. DataContext is a
/// <c>ProcessCutAwayViewModel</c>. Rows report hover to the view model, so the drawing lights up
/// the part under the pointer; number fields commit on Enter as well as on leaving the field.
/// </summary>
public partial class ProcessInspectorPanel : UserControl
{
    /// <summary>Initialises the panel.</summary>
    public ProcessInspectorPanel() => AvaloniaXamlLoader.Load(this);

    private void OnFieldKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || sender is not TextBox box)
            return;
        BindingOperations.GetBindingExpressionBase(box, TextBox.TextProperty)?.UpdateSource();
        e.Handled = true;
    }

    private void OnRowPointerEntered(object? sender, PointerEventArgs e)
    {
        if (sender is Control { DataContext: StackPartViewModel row } && DataContext is ProcessCutAwayViewModel vm)
            vm.HoveredPartId = row.Id;
    }

    private void OnRowPointerExited(object? sender, PointerEventArgs e)
    {
        if (sender is Control { DataContext: StackPartViewModel row } && DataContext is ProcessCutAwayViewModel vm
            && vm.HoveredPartId == row.Id)
            vm.HoveredPartId = null;
    }
}
