using Avalonia.Controls;
using Avalonia.Input;

namespace CAP.Avalonia.Views;

/// <summary>
/// Desktop window for picking the fabrication process. Shown with
/// <see cref="Window.ShowDialog(Window)"/>; the caller then reads
/// <see cref="ViewModels.Process.ProcessSelectionViewModel.Result"/>. The content, including the
/// click-to-confirm and keyboard handling, is <see cref="Process.ProcessSelectionView"/>.
/// </summary>
public partial class ProcessSelectionDialog : Window
{
    /// <summary>Creates the dialog.</summary>
    public ProcessSelectionDialog()
    {
        InitializeComponent();
    }

    /// <inheritdoc />
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (Content is Process.ProcessSelectionView view)
            view.HandleKey(e);
    }
}
