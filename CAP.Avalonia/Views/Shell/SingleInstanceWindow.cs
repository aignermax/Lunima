using Avalonia.Controls;

namespace CAP.Avalonia.Views.Shell;

/// <summary>
/// A non-modal tool window the shell keeps at most once: a second open request un-minimizes and
/// activates the open window instead of spawning a duplicate.
/// </summary>
internal sealed class SingleInstanceWindow<TWindow> where TWindow : Window
{
    private TWindow? _window;

    /// <summary>
    /// Activates the open window, or shows the one <paramref name="create"/> returns (null skips).
    /// </summary>
    public void ShowOrActivate(Window owner, Func<TWindow?> create)
    {
        if (_window is { IsVisible: true } existing)
        {
            // Un-minimize first: Activate() alone leaves a minimized window minimized,
            // which looks like the button silently did nothing.
            existing.WindowState = WindowState.Normal;
            existing.Activate();
            return;
        }

        if (create() is not { } window)
            return;
        _window = window;
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(_window, window))
                _window = null;
        };
        window.Show(owner);
    }
}
