using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using CAP.Avalonia.ViewModels.Process;
using CAP.Avalonia.Views.Shell.Hosting;

namespace CAP.Avalonia.Views.Process;

/// <summary>
/// The fabrication-process picker: a single click on a choice confirms and closes; Enter confirms
/// the keyboard selection, Escape cancels. Hosted by the desktop <see cref="ProcessSelectionDialog"/>
/// and by an in-page frame in the web app.
/// </summary>
public partial class ProcessSelectionView : UserControl
{
    /// <summary>
    /// True when the picker is embedded in the canvas instead of a dialog (the flyout of a die's
    /// process badge): confirming must not close the window it lives in, and Escape is left to
    /// the flyout, which closes without choosing.
    /// </summary>
    public bool IsInline { get; set; }

    /// <summary>Creates the view.</summary>
    public ProcessSelectionView()
    {
        InitializeComponent();
    }

    /// <inheritdoc />
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        // Inline, nothing else gives the card focus; without it Enter and the arrow keys do nothing.
        if (IsInline && DataContext is ProcessSelectionViewModel)
            Dispatcher.UIThread.Post(() => ChoiceList.Focus());
    }

    /// <summary>Moves keyboard focus to the choices (Enter and the arrow keys act on them).</summary>
    internal void FocusChoices() => ChoiceList.Focus();

    private void OnChoiceTapped(object? sender, TappedEventArgs e)
    {
        if (DataContext is not ProcessSelectionViewModel vm)
            return;
        if (sender is not Control { DataContext: ProcessChoiceItem item })
            return;

        vm.SelectedChoice = item;
        ConfirmAndClose(vm);
    }

    /// <inheritdoc />
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        HandleKey(e);
    }

    /// <summary>
    /// Escape cancels, Enter confirms. Also called by the hosting window for keys that reach it
    /// while nothing inside the view has focus.
    /// </summary>
    internal void HandleKey(KeyEventArgs e)
    {
        if (e.Handled)
            return;

        if (e.Key == Key.Escape && !IsInline)
        {
            e.Handled = true;
            ShellDialogs.Close(this);
        }
        else if (e.Key == Key.Enter && DataContext is ProcessSelectionViewModel vm && vm.CanConfirm)
        {
            e.Handled = true;
            ConfirmAndClose(vm);
        }
    }

    private void ConfirmAndClose(ProcessSelectionViewModel vm)
    {
        if (!vm.ConfirmCommand.CanExecute(null))
            return;

        vm.ConfirmCommand.Execute(null);
        if (!IsInline)
            ShellDialogs.Close(this);
    }
}
