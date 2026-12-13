using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using CAP.Avalonia.ViewModels.Library;

namespace CAP.Avalonia.Views.Panels;

/// <summary>Row-anchored recovery choices and the shared new-chiplet inputs.</summary>
public partial class LockedPdkFlyout : UserControl
{
    /// <summary>Initializes the flyout content.</summary>
    public LockedPdkFlyout() => InitializeComponent();

    private void CreateDie_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is LockedPdkActionsViewModel vm)
            Dispatcher.UIThread.Post(() => vm.CloseRequested?.Invoke());
    }
}
